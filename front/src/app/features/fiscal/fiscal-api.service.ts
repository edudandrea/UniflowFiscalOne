import { HttpClient } from '@angular/common/http';
import { Injectable, signal } from '@angular/core';

export interface FiscalCompany {
  id: string;
  name: string;
  taxId: string;
}

export const fiscalTaxes = {
  Cbs: 'CBS',
  IbsState: 'IBS estadual',
  IbsCity: 'IBS municipal',
  Selective: 'Imposto Seletivo',
  Icms: 'ICMS',
  Iss: 'ISS',
  Pis: 'PIS',
  Cofins: 'Cofins',
  Ipi: 'IPI',
} as const;

export type TaxCode = keyof typeof fiscalTaxes;
export type CreditStatus = 'Pendente' | 'Elegivel' | 'Apropriado' | 'Utilizado' | 'Inelegivel';
export type FiscalPage = 'dashboard' | 'documents' | 'simulation' | 'rules' | 'reform' | 'audit' | 'credits' | 'reports' | 'settings' | 'assistant';
export type TriState = '' | 'yes' | 'no';
export type TaxParameters = Partial<Record<TaxCode, { rate: number; reduction?: number; base?: number }>>;

export interface TaxOperation {
  operationDate: string;
  operationValue: number;
  originState: string;
  destinationState: string;
  destinationCityCode: number;
  ncm: string;
  classification: string;
  cfop: string;
  kind: 'Mercadoria' | 'Servico';
  direction: 'Venda' | 'Compra';
  regime: 'Regular' | 'SimplesComOpcaoRegular' | 'SimplesNoDas' | 'Mei' | 'Especifico';
  treatment: 'Padrao' | 'Parametrizado';
  accessoryObligationsMet?: boolean;
  ipiZfmException?: boolean;
  selectiveApplicable?: boolean;
  parameters: TaxParameters;
}

export interface Calculation {
  operationDate: string;
  lines: Array<{ code: TaxCode; base: number; rate: number; value: number; payable: number | null; source: string }>;
  warnings: string[];
  totalTaxes: number;
  totalPayable: number | null;
}

export const fiscalReferenceKinds = {
  Estabelecimento: 'Estabelecimento', GrupoEconomico: 'Grupo econômico', Cliente: 'Cliente', Fornecedor: 'Fornecedor',
  Unidade: 'Unidade de medida', Ncm: 'NCM', Cest: 'CEST', Cfop: 'CFOP', Cst: 'CST', Classificacao: 'cClassTrib',
  Origem: 'Origem da mercadoria', Operacao: 'Operação fiscal',
} as const;
export type FiscalReferenceKind = keyof typeof fiscalReferenceKinds;
export interface FiscalReference {
  id: string;
  kind: FiscalReferenceKind;
  code: string;
  description: string;
  startsOn: string;
  endsOn: string | null;
  authority: string;
}
export interface CreditProjection { month: number; startingBalance: number; estimatedUse: number; remainingBalance: number }

export interface Rule {
  id: string;
  code: TaxCode;
  startsOn: string;
  endsOn: string;
  destinationState?: string;
  destinationCityCode?: number;
  ncm?: string;
  classification?: string;
  cfop?: string;
  rate: number;
  reduction: number;
  legalBasis: string;
}

export interface Summary {
  documents: number;
  pendingAudit: number;
  credits: Array<{ tax: TaxCode; status: CreditStatus; amount: number }>;
  sales: Array<{ year: number; simulations: number; base: number; payable: number }>;
}

export interface Simulation {
  id: string;
  operationDate: string;
  direction: string;
  base: number;
  payable: number | null;
}

export interface CalendarYear { year: number; legacyShare: number; ibsTransitionShare: number; description: string }
export interface Calendar { source: string; law: string; years: CalendarYear[]; expiring: Rule[] }
export interface Projection {
  year: number;
  deltaFromBaseline: number | null;
  marginAtOperationValue: number | null;
  suggestedPrice: number | null;
  calculation: Calculation;
}

export interface DocumentRow { id: string; accessKey: string; issuedOn: string; direction: string; total: number }
export interface DocumentDetail {
  accessKey: string;
  items: Array<{ number: number; code: string; ncm: string; cfop: string; classification: string; cst: string; base: number | null;
    taxes: Array<{ tax: TaxCode; effectiveRate: number | null; amount: number | null }> }>;
}
export interface Finding { id: string; documentId: string; item: number; severity: string; message: string; status: string; resolution?: string }
export interface Credit { id: string; documentId: string; tax: TaxCode; amount: number; status: CreditStatus }
export interface CreditEvent { id: string; status: CreditStatus; evidence: string; recordedAt: string }

export function fiscalToday() {
  return new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Sao_Paulo' }).format(new Date());
}

@Injectable({ providedIn: 'root' })
export class FiscalApiService {
  private readonly base = 'http://localhost:5058/api/fiscal/companies';
  readonly companies = signal<FiscalCompany[]>([]);
  readonly selected = signal<FiscalCompany | null>(null);

  constructor(private readonly http: HttpClient) {}

  loadCompanies() {
    return this.http.get<FiscalCompany[]>(this.base);
  }

  registerCompany(name: string, taxId: string) {
    return this.http.post<FiscalCompany>(this.base, { name, taxId });
  }

  get<T>(companyId: string, path: string) {
    return this.http.get<T>(this.url(companyId, path));
  }

  post<T>(companyId: string, path: string, body: unknown) {
    return this.http.post<T>(this.url(companyId, path), body);
  }

  private url(companyId: string, path: string) {
    return this.base + '/' + encodeURIComponent(companyId) + '/' + path;
  }
}
