import { ChangeDetectorRef, Component, EventEmitter, Input, OnChanges, Output } from '@angular/core';
import Swal from 'sweetalert2';
import { CompositionPanelComponent } from './components/composition-panel/composition-panel.component';
import { PriceSimulatorComponent } from './components/price-simulator/price-simulator.component';
import { PriceTableComponent } from './components/price-table/price-table.component';
import { ProductHeaderComponent } from './components/product-header/product-header.component';
import { ScenarioPanelComponent } from './components/scenario-panel/scenario-panel.component';
import {
  CalculatePriceRequest,
  CalculatePriceResponse,
  ChannelPriceRow,
  CompositionGroup,
  PriceComponentResponse,
  PricingMode,
  PricingWorkspace,
} from './models/pricing.models';
import { PricingApiService } from './services/pricing-api.service';

@Component({
  selector: 'app-pricing-page',
  imports: [
    ProductHeaderComponent,
    ScenarioPanelComponent,
    CompositionPanelComponent,
    PriceTableComponent,
    PriceSimulatorComponent,
  ],
  template: `
    @if (!productId) {
      <section class="panel loading-panel">Selecione o item em Produtos e Serviços para calcular o preço.</section>
    } @else if (loading) {
      <section class="panel loading-panel">Carregando dados da API...</section>
    } @else if (workspace && result) {
      <app-product-header
        [product]="workspace.product"
        [tabs]="tabs"
        (actions)="showActions()"
      />

      <div class="content-grid">
        <section class="main-column">
          <div class="banner">
            <div>
              <strong>Preco inteligente para um futuro mais competitivo.</strong>
              <span>Considere custos, tributos e estrategia em um so lugar.</span>
            </div>
            <p>"Precificar bem hoje e crescer amanha."</p>
          </div>

          <app-scenario-panel
            [scenario]="workspace.scenario"
            [channels]="workspace.channels"
            [selectedChannelName]="selectedChannelName"
            (channelChange)="selectChannel($event)"
            (reload)="loadWorkspace(true)"
          />

          @if (result.taxCalculation?.warnings?.length) {
            <section class="panel">
              <h2>Premissas tributárias a revisar</h2>
              <ul>@for (warning of result.taxCalculation?.warnings; track $index) { <li>{{ warning }}</li> }</ul>
              <button type="button" class="outline-button" (click)="openSimulation.emit()">Abrir simulador tributário</button>
            </section>
          }
          <app-composition-panel [groups]="compositionGroups" (edit)="editComponents()" />

          <app-price-table
            [rows]="channelRows"
            (recalculate)="recalculateAll()"
            (simulate)="selectChannel($event)"
          />
        </section>

        <app-price-simulator
          [lastUpdate]="workspace.lastUpdate"
          [mode]="simulationMode"
          [desiredMargin]="request.desiredMargin"
          [currentPrice]="request.currentPrice"
          [suggestedPrice]="result.suggestedPrice"
          [minimumPrice]="result.minimumPrice"
          [targetPrice]="result.targetPrice"
          [costShare]="costShare"
          [expenseShare]="expenseShare"
          [taxShare]="taxShare"
          (modeChange)="simulationMode = $event"
          (marginChange)="updateMargin($event)"
          (apply)="applyPrice()"
        />
      </div>
    } @else {
      <section class="panel loading-panel">
        Nao foi possivel carregar os dados de formacao de preco pela API.
      </section>
    }
  `,
})
export class PricingPageComponent implements OnChanges {
  @Output() companyChange = new EventEmitter<string>();

  protected readonly tabs = [
    'Visao Geral',
    'Formacao de Preco',
    'Custos',
    'Tributacao',
    'Canais de Venda',
    'Simulacoes',
  ];

  protected loading = true;
  protected simulationMode: PricingMode = 'margin';
  protected selectedChannelName = '';
  protected workspace: PricingWorkspace | null = null;
  protected result: CalculatePriceResponse | null = null;
  protected request: CalculatePriceRequest = {} as CalculatePriceRequest;

  @Input() productId = '';
  @Input() companyId?: string;
  @Output() openSimulation = new EventEmitter<void>();
  private requestVersion = 0;

  constructor(private readonly pricingApi: PricingApiService, private readonly cdr: ChangeDetectorRef) {}

  ngOnChanges(): void {
    this.loadWorkspace();
  }

  protected loadWorkspace(showSuccess = false): void {
    this.loading = true;
    const version = ++this.requestVersion;
    if (!this.productId) return;
    this.workspace = null;
    this.result = null;
    this.pricingApi.getWorkspace(this.productId, this.companyId).subscribe({
      next: (workspace) => {
        if (version !== this.requestVersion) return;
        this.workspace = workspace;
        this.request = { ...workspace.calculationRequest };
        this.selectedChannelName = workspace.scenario.selectedChannel;
        this.companyChange.emit(workspace.scenario.company);
        this.simulate(showSuccess ? 'Cenario carregado pela API.' : undefined);
      },
      error: () => { if (version !== this.requestVersion) return; this.loading = false; this.cdr.markForCheck();
        Swal.fire({
          title: 'API indisponivel',
          text: 'Nao foi possivel carregar os dados de formacao de preco do backend.',
          icon: 'error',
          confirmButtonColor: '#00a98f',
        });
      },
    });
  }

  protected updateMargin(value: number): void {
    this.request = {
      ...this.request,
      desiredMargin: Number(value),
    };
    this.simulate();
  }

  protected selectChannel(channelName: string): void {
    if (!this.workspace) {
      return;
    }

    const channel = this.workspace.channels.find((item) => item.name === channelName);
    if (!channel) {
      return;
    }

    this.selectedChannelName = channel.name;
    this.request = {
      ...this.request,
      salesChannelId: channel.id,
      currentPrice: channel.currentPrice,
      taxableBase: 0,
      expenses: channel.expenses,
    };
    this.simulate(`${channel.name} selecionado.`);
  }

  protected get compositionGroups(): CompositionGroup[] {
    if (!this.result) {
      return [];
    }

    const components = this.result.components;
    const costLines = this.linesFor(components, [0, 1, 2, 3, 7]);
    const expenseLines = this.linesFor(components, [8, 9, 10, 11], true);
    const taxLines = this.linesFor(components, [4, 5, 6, 12]);

    return [
      {
        icon: 'C',
        step: '1. Custos',
        title: 'Custos',
        total: this.sum(costLines),
        lines: costLines,
      },
      {
        icon: 'D',
        step: '2. Despesas da Venda',
        title: 'Despesas da Venda',
        total: this.sum(expenseLines),
        lines: expenseLines,
      },
      {
        icon: '%',
        step: '3. Tributos',
        title: 'Tributos Estimados',
        total: this.sum(taxLines),
        lines: taxLines,
      },
      {
        icon: 'R',
        step: '4. Resultado',
        title: 'Resultado',
        total: this.result.suggestedPrice,
        kind: 'result',
        lines: [
          { label: 'Margem desejada', value: this.request.desiredMargin, percent: true },
          { label: 'Margem calculada', value: this.result.margin, percent: true },
          { label: 'Preco minimo', value: this.result.minimumPrice },
        ],
      },
    ];
  }

  protected get channelRows(): ChannelPriceRow[] {
    if (!this.workspace || !this.result) {
      return [];
    }

    return this.workspace.channels.map((channel) => ({
      name: channel.name,
      currentPrice: channel.currentPrice,
      suggestedPrice: this.roundMoney(this.result!.targetPrice * channel.multiplier),
      margin: this.result!.margin,
      status: channel.status,
    }));
  }

  protected get costShare(): number {
    return this.share([0, 1, 2, 3, 7]);
  }

  protected get expenseShare(): number {
    return this.share([8, 9, 10, 11]);
  }

  protected get taxShare(): number {
    return this.share([4, 5, 6, 12]);
  }

  protected applyPrice(): void {
    if (!this.result || !this.companyId || this.result.status !== 1) {
      this.openSimulation.emit();
      return;
    }
    const { formationId } = this.result;
    void Swal.fire({
      title: 'Enviar preço para aprovação', input: 'text', inputLabel: 'Responsável pelo envio',
      showCancelButton: true, confirmButtonText: 'Enviar',
      inputValidator: value => value.trim() ? undefined : 'Informe o responsável.',
    }).then(dialog => {
      if (!dialog.isConfirmed || !this.companyId) return;
      this.pricingApi.setStatus(this.companyId, formationId, 2, dialog.value, 'Formação enviada pela tela de preços.').subscribe({
        next: () => void Swal.fire('Enviado para aprovação', formationId, 'success'),
        error: () => void Swal.fire('Formação indisponível', 'Confira a situação da formação antes de reenviar.', 'error'),
      });
    });
  }

  protected showActions(): void {
    this.openSimulation.emit();
  }

  protected editComponents(): void {
    Swal.fire({
      title: 'Componentes da API',
      text: 'Os componentes exibidos vieram da memoria de calculo retornada pelo backend.',
      icon: 'info',
      confirmButtonColor: '#00a98f',
    });
  }

  protected recalculateAll(): void {
    this.simulate('Canais recalculados com a margem atual.');
  }

  private simulate(successMessage?: string): void {
    const version = ++this.requestVersion;
    this.pricingApi.simulate(this.request).subscribe({
      next: (result) => {
        if (version !== this.requestVersion) return;
        this.result = result;
        this.cdr.markForCheck();
        this.loading = false;

        if (successMessage) {
          Swal.fire({
            title: successMessage,
            icon: 'success',
            timer: 1400,
            showConfirmButton: false,
          });
        }
      },
      error: () => { if (version !== this.requestVersion) return; this.loading = false; this.cdr.markForCheck();
        Swal.fire({
          title: 'Falha no calculo',
          text: 'O backend nao conseguiu simular a formacao de preco.',
          icon: 'error',
          confirmButtonColor: '#00a98f',
        });
      },
    });
  }

  private linesFor(components: PriceComponentResponse[], types: number[], preferPercent = false) {
    return components
      .filter((component) => types.includes(component.type))
      .map((component) => ({
        label: component.description,
        value: preferPercent && component.percentage !== null && component.percentage !== undefined
          ? component.percentage
          : component.value,
        percent: preferPercent && component.percentage !== null && component.percentage !== undefined,
      }));
  }

  private share(types: number[]): number {
    if (!this.result || this.result.suggestedPrice <= 0) {
      return 0;
    }

    const total = this.result.components
      .filter((component) => types.includes(component.type))
      .reduce((sum, component) => sum + Math.abs(component.value), 0);

    return (total / this.result.suggestedPrice) * 100;
  }

  private sum(lines: Array<{ value: number; percent?: boolean }>): number {
    return lines.reduce((total, line) => total + (line.percent ? 0 : line.value), 0);
  }

  private formatCurrency(value: number): string {
    return new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' }).format(value);
  }

  private roundMoney(value: number): number {
    return Math.round((value + Number.EPSILON) * 100) / 100;
  }
}
