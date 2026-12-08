import { DecimalPipe, NgTemplateOutlet, PercentPipe } from '@angular/common';
import { ChangeDetectorRef, Component, Input, OnChanges, inject, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import {
  Calculation, Calendar, Credit, CreditEvent, CreditProjection, CreditStatus, DocumentDetail, DocumentRow, Finding, FiscalApiService,
  FiscalCompany, FiscalPage, FiscalReference, FiscalReferenceKind, Projection, Rule, Simulation, Summary, TaxCode, TaxOperation,
  TaxParameters, TriState, fiscalReferenceKinds, fiscalTaxes, fiscalToday,
} from './fiscal-api.service';
import { ProductServicesApiService } from '../catalog/services/product-services-api.service';
import { ProductServiceListItem } from '../catalog/models/product-service.models';
import { PricingApiService } from '../pricing/services/pricing-api.service';
import { CalculatePriceRequest } from '../pricing/models/pricing.models';

@Component({
  selector: 'app-fiscal-page',
  imports: [FormsModule, NgTemplateOutlet, DecimalPipe, PercentPipe],
  templateUrl: './fiscal-page.component.html',
  styleUrl: './fiscal-page.component.scss',
})
export class FiscalPageComponent implements OnChanges {
  @Input({ required: true }) page!: FiscalPage;
  @Input() company: FiscalCompany | null = null;
  readonly summaryChange = output<Summary>();
  protected readonly api = inject(FiscalApiService);
  private readonly catalog = inject(ProductServicesApiService);
  private readonly pricing = inject(PricingApiService);
  private readonly cdr = inject(ChangeDetectorRef);
  protected readonly names: Record<FiscalPage, string> = {
    dashboard: 'Dashboard executivo', documents: 'Documentos fiscais', simulation: 'Simulador tributário',
    rules: 'Central tributária', reform: 'Reforma tributária e planejamento', audit: 'Auditoria fiscal',
    credits: 'Créditos tributários', reports: 'Relatórios fiscais', settings: 'Cadastros fiscais e integrações',
    assistant: 'Assistente fiscal',
  };
  protected readonly taxNames = fiscalTaxes;
  protected readonly taxCodes = Object.keys(fiscalTaxes) as TaxCode[];
  protected readonly statusNames: Record<CreditStatus, string> = {
    Pendente: 'Pendente', Elegivel: 'Elegível', Apropriado: 'Apropriado', Utilizado: 'Utilizado', Inelegivel: 'Inelegível',
  };
  protected readonly years = Array.from({ length: 8 }, (_, i) => i + 2026);
  protected readonly selections = [{ value: '', label: 'A confirmar' }, { value: 'yes', label: 'Sim' }, { value: 'no', label: 'Não' }];
  protected priceTable: Array<{id: string; productId: string; targetPrice: number; calculatedMargin: number; calculationDate: string}> = [];
  protected priceHistory: Array<{id: string; productId: string; priceFormationId: string; newPrice: number; approvedBy: string; reason: string; approvedAt: string}> = [];
  protected summary: Summary | null = null;
  protected calculation: Calculation | null = null;
  protected simulationHistory: Simulation[] = [];
  protected rules: Rule[] = [];
  protected projection: Projection[] = [];
  protected calendar: Calendar | null = null;
  protected documents: DocumentRow[] = [];
  protected document: DocumentDetail | null = null;
  protected audit: Finding[] = [];
  protected credits: Credit[] = [];
  protected creditHistory: CreditEvent[] = [];
  protected historyCreditId = '';
  protected error = '';
  protected message = '';
  protected busy = false;
  protected references: FiscalReference[] = [];
  protected readonly refNames = fiscalReferenceKinds;
  protected readonly refKinds = Object.keys(fiscalReferenceKinds) as FiscalReferenceKind[];
  protected reference = { kind: 'Estabelecimento' as FiscalReferenceKind, code: '', description: '', startsOn: fiscalToday(), endsOn: '', authority: '' };
  protected creditProjection: CreditProjection[] = [];
  protected projectionTax: TaxCode = 'Cbs';
  protected projectionDebit = 0;
  protected projectionMonths = 6;
  protected assistantEnabled = false;
  protected assistantQuestion = '';
  protected assistantAnswer: { answer: string; sources: string[] } | null = null;
  protected companyName = '';
  protected companyTaxId = '';
  protected selectedFiles: File[] = [];
  protected evidence = '';
  protected reviewer = '';
  protected formationId = '';
  protected pricingProducts: ProductServiceListItem[] = [];
  protected pricingProductId = '';
  protected calculatedFormationId = '';
  protected calculatedPrice: number | null = null;
  protected channelName = '';
  protected policyName = '';
  protected channelCommission = 0;
  protected operation: TaxOperation = {
    operationDate: fiscalToday(), operationValue: 0, originState: '', destinationState: '', destinationCityCode: 0,
    ncm: '', classification: '', cfop: '', kind: 'Mercadoria', direction: 'Venda', regime: 'Regular', treatment: 'Padrao', parameters: {},
  };
  protected accessory: TriState = '';
  protected zfm: TriState = '';
  protected selective: TriState = '';
  protected effectiveCost: number | null = null;
  protected targetMargin: number | null = null;
  protected recoverablePurchaseCredits = 0;
  protected comparisonStates = '';
  protected comparisons: Array<{ state: string; calculation: Calculation }> = [];
  protected parameters: Array<{ code: TaxCode; rate: number | null; reduction: number | null; base: number | null }> = [];
  protected annual: Array<{ year: number; code: TaxCode; rate: number | null }> = [];
  protected rule = {
    code: 'Cbs' as TaxCode, startsOn: fiscalToday(), endsOn: '', rate: 0, reduction: 0,
    destinationState: '', destinationCityCode: null as number | null, ncm: '', classification: '', cfop: '', legalBasis: '',
  };
  private loadVersion = 0;

  ngOnChanges(): void {
    this.calculation = null;
    this.document = null;
    this.projection = [];
    this.comparisons = [];
    this.creditHistory = [];
    this.historyCreditId = '';
    this.error = '';
    this.message = '';
    void this.refresh();
  }

  protected async refresh(): Promise<void> {
    const version = ++this.loadVersion;
    const company = this.company;
    this.summary = null;
    this.priceTable = [];
    this.priceHistory = [];
    this.rules = [];
    this.simulationHistory = [];
    this.calendar = null;
    this.documents = [];
    this.audit = [];
    this.credits = [];
    this.references = [];
    if (!company) {
      this.busy = false;
      return;
    }
    const id = company.id;
    const read = <T>(path: string) => firstValueFrom(this.api.get<T>(id, path));
    const commit = <T>(assign: (data: T) => void) => (data: T) => {
      if (version === this.loadVersion) assign(data);
    };
    this.busy = true;
    try {
      switch (this.page) {
        case 'reports':
          await Promise.all([
            read<Summary>('summary').then(commit(data => { this.summary = data; this.summaryChange.emit(data); })),
            firstValueFrom(this.pricing.getReport<typeof this.priceTable>(id, 'table')).then(commit(data => (this.priceTable = data))),
            firstValueFrom(this.pricing.getReport<typeof this.priceHistory>(id, 'history')).then(commit(data => (this.priceHistory = data))),
          ]);
          break;
        case 'dashboard':
          await read<Summary>('summary').then(commit(data => { this.summary = data; this.summaryChange.emit(data); }));
          break;
        case 'assistant':
          await read<{ enabled: boolean }>('assistant').then(commit(data => (this.assistantEnabled = data.enabled)));
          await read<Summary>('summary').then(commit(data => { this.summary = data; this.summaryChange.emit(data); }));
          break;
        case 'settings':
          await read<FiscalReference[]>('references').then(commit(data => (this.references = data)));
          break;
        case 'rules':
          await read<Rule[]>('rules').then(commit(data => (this.rules = data)));
          break;
        case 'reform':
          await read<Calendar>('calendar').then(commit(data => (this.calendar = data)));
          break;
        case 'simulation':
          await Promise.all([
            read<Simulation[]>('simulations').then(commit(data => (this.simulationHistory = data))),
            firstValueFrom(this.catalog.getProducts()).then(commit(data => (this.pricingProducts = data))),
          ]);
          break;
        case 'documents':
          await read<DocumentRow[]>('documents').then(commit(data => (this.documents = data)));
          break;
        case 'audit':
          await read<Finding[]>('audit').then(commit(data => (this.audit = data)));
          break;
        case 'credits':
          await read<Credit[]>('credits').then(commit(data => (this.credits = data)));
          break;
      }
    } catch (error) {
      if (version === this.loadVersion) this.error = this.errorText(error);
    } finally {
      if (version === this.loadVersion) {
        this.busy = false;
        this.cdr.markForCheck();
      }
    }
  }

  protected taxLabel(code: TaxCode): string { return this.taxNames[code]; }

  protected registerCompany(): void {
    void this.run(async () => {
      const company = await firstValueFrom(this.api.registerCompany(this.companyName, this.companyTaxId));
      this.api.companies.update(items => [...items, company].sort((a, b) => a.name.localeCompare(b.name)));
      this.api.selected.set(company);
      localStorage.setItem('uniflow-company', company.id);
      this.companyName = '';
      this.companyTaxId = '';
    });
  }

  protected saveReference(): void {
    void this.run(async id => {
      await firstValueFrom(this.api.post(id, 'references', { ...this.reference, endsOn: this.reference.endsOn || null }));
      await this.refresh();
      this.message = 'Referência registrada.';
    });
  }

  protected projectCredits(): void {
    void this.run(async id => {
      const query = new URLSearchParams({
        tax: this.projectionTax, monthlyDebit: String(this.projectionDebit), months: String(this.projectionMonths),
      });
      this.creditProjection = await firstValueFrom(this.api.get<CreditProjection[]>(id, 'credits/projection?' + query));
    });
  }

  protected askAssistant(): void {
    void this.run(async id => {
      this.assistantAnswer = null;
      this.assistantAnswer = await firstValueFrom(this.api.post<{ answer: string; sources: string[] }>(
        id, 'assistant', { question: this.assistantQuestion }));
    });
  }

  protected saveRule(): void {
    void this.run(async id => {
      await firstValueFrom(this.api.post(id, 'rules', this.rule));
      await this.refresh();
      this.message = 'Regra registrada.';
    });
  }

  protected simulate(): void {
    if (this.page === 'reform') {
      void this.run(async id => {
        this.projection = [];
        const years: Record<number, TaxParameters> = {};
        for (const row of this.annual) {
          if (row.rate === null) throw new Error('Informe a alíquota de cada premissa anual.');
          (years[row.year] ??= {})[row.code] = { rate: row.rate };
        }
        this.projection = await firstValueFrom(this.api.post<Projection[]>(id, 'projection', {
          operation: this.buildOperation(), years, effectiveCost: this.effectiveCost, targetMargin: this.targetMargin,
        }));
      });
      return;
    }

    void this.run(async id => {
      this.calculation = null;
      this.comparisons = [];
      const operation = this.buildOperation();
      const save = (input: TaxOperation) =>
        firstValueFrom(this.api.post<{ calculation: Calculation }>(id, 'simulations', input));
      const states = [...new Set(this.comparisonStates.toUpperCase().split(/[\s,]+/).filter(Boolean))];
      if (states.length > 10 || states.some(state => !/^[A-Z]{2}$/.test(state))) {
        throw new Error('Informe até dez UFs de destino separadas por vírgula.');
      }
      this.calculation = (await save(operation)).calculation;
      for (const state of states) {
        const result = await save({ ...operation, destinationState: state, destinationCityCode: 0 });
        this.comparisons.push({ state, calculation: result.calculation });
      }
      await this.refresh();
    });
  }

  protected showSimulation(row: Simulation): void {
    void this.run(async id => {
      const response = await firstValueFrom(this.api.get<{ result: Calculation }>(id, 'simulations/' + row.id));
      this.calculation = response.result;
      this.comparisons = [];
    });
  }

  protected calculatePrice(): void {
    if (this.operation.direction === 'Compra') {
      this.error = 'Use uma operação de venda para calcular um preço.';
      return;
    }
    void this.run(async id => {
      this.calculatedFormationId = '';
      this.calculatedPrice = null;
      const { operationValue, parameters, ...operation } = this.buildOperation();
      const workspace = await firstValueFrom(this.pricing.getWorkspace(this.pricingProductId, id));
      const request: CalculatePriceRequest = {
        ...workspace.calculationRequest, ...operation, currentPrice: operationValue, taxableBase: 0,
        ncm: operation.ncm || workspace.calculationRequest.ncm,
        classification: operation.classification || workspace.calculationRequest.classification,
        taxParameters: parameters, recoverablePurchaseCredits: this.recoverablePurchaseCredits,
        desiredMargin: this.targetMargin ?? workspace.calculationRequest.desiredMargin,
      };
      const result = await firstValueFrom(this.pricing.simulate(request));
      this.calculation = result.taxCalculation ?? null;
      this.calculatedFormationId = result.formationId;
      this.calculatedPrice = result.targetPrice;
    });
  }

  protected selectFiles(event: Event): void {
    this.selectedFiles = Array.from((event.target as HTMLInputElement).files ?? []);
  }

  protected importFiles(): void {
    void this.run(async id => {
      const taxId = this.company?.taxId;
      if (!taxId || this.selectedFiles.length < 1 || this.selectedFiles.length > 100) {
        throw new Error('Selecione de 1 a 100 arquivos XML.');
      }
      const failures: string[] = [];
      let imported = 0;
      let duplicates = 0;
      for (const file of this.selectedFiles) {
        try {
          if (file.size > 2_000_000) throw new Error('O arquivo excede 2 MB.');
          const result = await firstValueFrom(this.api.post<{ duplicate: boolean }>(id, 'documents', {
            companyTaxId: taxId, xml: await file.text(),
          }));
          if (result.duplicate) duplicates++;
          else imported++;
        } catch (error) {
          failures.push(file.name + ' — ' + this.errorText(error));
        }
      }
      await this.refresh();
      this.message = imported + ' importado(s), ' + duplicates + ' já existente(s).';
      await this.refreshSummary(id);
      this.error = failures.join('\n');
    });
  }

  protected showDocument(documentId: string): void {
    void this.run(async id => {
      this.document = await firstValueFrom(this.api.get<DocumentDetail>(id, 'documents/' + documentId));
    });
  }

  protected resolve(row: Finding): void {
    void this.run(async id => {
      await firstValueFrom(this.api.post(id, 'audit/' + row.id + '/resolve', { evidence: this.evidence }));
      this.evidence = '';
      await this.refresh();
      await this.refreshSummary(id);
    });
  }

  protected updateCredit(row: Credit, status: CreditStatus): void {
    void this.run(async id => {
      await firstValueFrom(this.api.post(id, 'credits/' + row.id + '/status', { status, evidence: this.evidence }));
      this.evidence = '';
      await this.refresh();
      await this.refreshSummary(id);
    });
  }

  protected showCreditHistory(row: Credit): void {
    void this.run(async id => {
      this.creditHistory = await firstValueFrom(this.api.get<CreditEvent[]>(id, 'credits/' + row.id + '/history'));
      this.historyCreditId = row.id;
    });
  }

  protected priceStatus(status: 2 | 3): void {
    void this.run(async id => {
      await firstValueFrom(this.pricing.setStatus(id, this.formationId, status, this.reviewer, this.evidence));
      this.message = status === 2 ? 'Formação enviada para aprovação.' : 'Formação aprovada.';
    });
  }

  protected createPricingSetting(kind: 'channels' | 'policies'): void {
    void this.run(async id => {
      const body = kind === 'channels'
        ? { name: this.channelName, commissionRate: this.channelCommission }
        : { name: this.policyName, desiredMargin: this.targetMargin, minimumMargin: 0 };
      await firstValueFrom(this.pricing.createSetting(id, kind, body));
      this.message = 'Cadastro salvo.';
    });
  }

  protected exportReport(): void {
    if (!this.summary) return;
    const lines = [
      'Tipo;Exercício;Tributo;Situação;Quantidade;Base;Valor',
      ...this.summary.sales.map(row => ['Simulações de venda', row.year, '', '', row.simulations, row.base, row.payable].join(';')),
      ...this.summary.credits.map(row => ['Crédito', '', this.taxNames[row.tax], this.statusNames[row.status], '', '', row.amount].join(';')),
      ['Documentos', '', '', '', this.summary.documents, '', ''].join(';'),
      ['Auditorias pendentes', '', '', '', this.summary.pendingAudit, '', ''].join(';'),
    ];
    const url = URL.createObjectURL(new Blob(['\uFEFF', lines.join('\r\n')], { type: 'text/csv;charset=utf-8' }));
    const anchor = window.document.createElement('a');
    anchor.href = url;
    anchor.download = 'relatorio-fiscal.csv';
    anchor.click();
    URL.revokeObjectURL(url);
  }

  private async refreshSummary(id: string): Promise<void> {
    const summary = await firstValueFrom(this.api.get<Summary>(id, 'summary'));
    if (this.company?.id === id) this.summaryChange.emit(summary);
  }

  private buildOperation(): TaxOperation {
    const parameters: TaxParameters = {};
    for (const row of this.parameters) {
      if (row.rate === null) throw new Error('Informe a alíquota de cada premissa.');
      parameters[row.code] = { rate: row.rate, reduction: row.reduction ?? undefined, base: row.base ?? undefined };
    }
    const flag = (value: TriState) => value === '' ? undefined : value === 'yes';
    return {
      ...this.operation,
      destinationCityCode: this.operation.destinationCityCode || 0,
      accessoryObligationsMet: flag(this.accessory), ipiZfmException: flag(this.zfm),
      selectiveApplicable: flag(this.selective), parameters,
    };
  }

  private async run(task: (companyId: string) => Promise<void>): Promise<void> {
    if (this.busy) return;
    this.busy = true;
    this.error = '';
    this.message = '';
    try {
      await task(this.company?.id ?? '');
    } catch (error) {
      this.error = this.errorText(error);
    } finally {
      this.busy = false;
      this.cdr.markForCheck();
    }
  }

  private errorText(error: unknown): string {
    if (typeof error === 'object' && error !== null && 'error' in error) {
      const body = error.error;
      if (typeof body === 'object' && body !== null && 'error' in body && typeof body.error === 'string') return body.error;
      return 'A API não conseguiu concluir a operação.';
    }
    return error instanceof Error ? error.message : 'A operação falhou.';
  }
}
