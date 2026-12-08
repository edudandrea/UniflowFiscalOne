import { DecimalPipe, PercentPipe } from '@angular/common';
import { FiscalPageComponent } from '../../features/fiscal/fiscal-page.component';
import { FiscalApiService, Summary } from '../../features/fiscal/fiscal-api.service';
import { Component, effect, inject, signal } from '@angular/core';
import Swal from 'sweetalert2';
import { ProductServicesPageComponent } from '../../features/catalog/product-services-page.component';
import { PricingPageComponent } from '../../features/pricing/pricing-page.component';
import { AppModule, SidebarComponent } from './sidebar.component';
import { TopbarComponent } from './topbar.component';

@Component({
  selector: 'app-layout',
  imports: [DecimalPipe, PercentPipe, FiscalPageComponent, SidebarComponent, TopbarComponent, ProductServicesPageComponent, PricingPageComponent],
  template: `
    <div class="app-shell">
      <app-sidebar [activeModule]="activeModule" (openCatalog)="catalogKind = $event; activeModule = 'catalog'" (navigate)="activeModule = $event" />
      <main class="workspace">
        <app-topbar [company]="fiscal.selected()" [companies]="fiscal.companies()" (companyChange)="selectCompany($event)" (notice)="showSystemNotice()" />
        <section class="dashboard-hero" aria-label="Visao fiscal">
          <div class="welcome-copy">
            <h1>Ola, Eduardo!</h1>
            <p>Visao fiscal para um futuro mais simples.</p>
          </div>

          <div class="hero-motto">
            <span>SIMPLES</span>
            <span>INTELIGENTE</span>
            <span>HUMANO</span>
          </div>

          <div class="metric-card">
            <span>Empresas</span>
            <strong>{{ fiscal.companies().length }}</strong>
            <small>Empresas cadastradas</small>
          </div>
          <div class="metric-card">
            <span>Docs.</span>
            <strong>{{ summary()?.documents ?? '—' }}</strong>
            <small>Importados</small>
          </div>
          <div class="metric-card">
            <span>Carga</span>
            <strong>{{ burden() === null ? '—' : (burden() | percent:'1.2-2':'pt-BR') }}</strong>
            <small>Estimativa de vendas</small>
          </div>
          <div class="metric-card">
            <span>Créditos</span>
            <strong>{{ creditBalance() === null ? '—' : ('R$ ' + (creditBalance() | number:'1.2-2':'pt-BR')) }}</strong>
            <small>Saldo apropriado</small>
          </div>
        </section>

        <section class="insight-row" aria-label="Indicadores operacionais">
          <article class="growth-card">
            <h2>Gestao fiscal que acompanha o seu crescimento.</h2>
            <button type="button" aria-label="Abrir gestão fiscal" (click)="activeModule = 'dashboard'">-></button>
          </article>

          <article class="documents-card">
            <h2>Situacao dos Documentos</h2>
            <div class="document-content">
              <div class="document-donut">
                <strong>{{ summary()?.documents ?? '—' }}</strong>
                <span>Importados</span>
              </div>
              <dl>
                <div><dt>Importados</dt><dd>{{ summary()?.documents ?? '—' }}</dd></div>
                <div><dt>Pendências</dt><dd>{{ summary()?.pendingAudit ?? '—' }}</dd></div>

              </dl>
            </div>
          </article>
        </section>

        @if (activeModule === 'catalog') {
          <app-product-services-page [kind]="catalogKind" (openPricing)="productId = $event; activeModule = 'pricing'" />
        } @else if (activeModule === 'pricing') {
          <app-pricing-page [productId]="productId" [companyId]="fiscal.selected()?.id" (openSimulation)="activeModule = 'simulation'" />
        } @else {
          @defer {
            @for (company of [fiscal.selected()]; track company?.id) {
              <app-fiscal-page [page]="activeModule" [company]="company" (summaryChange)="summary.set($event)" />
            }
          } @placeholder {
            <section class="panel loading-panel">Carregando módulo fiscal…</section>
          }
        }
      </main>
    </div>
  `,
})
export class AppLayoutComponent {
  protected readonly fiscal = inject(FiscalApiService);
  protected readonly summary = signal<Summary | null>(null);
  protected productId = '';
  protected catalogKind: 'Product' | 'Service' | 'All' = 'Product';

  constructor() {
    this.fiscal.loadCompanies().subscribe({
      next: companies => {
        this.fiscal.companies.set(companies);
        this.selectCompany(localStorage.getItem('uniflow-company') ?? companies[0]?.id ?? '');
      },
      error: () => {},
    });

    effect(onCleanup => {
      const company = this.fiscal.selected();
      this.summary.set(null);
      if (company) {
        const request = this.fiscal.get<Summary>(company.id, 'summary').subscribe({
          next: data => this.summary.set(data), error: () => {},
        });
        onCleanup(() => request.unsubscribe());
      }
    });
  }

  protected selectCompany(id: string): void {
    this.fiscal.selected.set(this.fiscal.companies().find(company => company.id === id) ?? null);
    localStorage.setItem('uniflow-company', id);
  }

  protected burden(): number | null {
    const row = this.summary()?.sales.at(-1);
    return row && row.base > 0 ? row.payable / row.base : null;
  }

  protected creditBalance(): number | null {
    return this.summary()?.credits.filter(row => row.status === 'Apropriado').reduce((sum, row) => sum + row.amount, 0) ?? null;
  }
  protected activeModule: AppModule = 'catalog';

  protected showSystemNotice(): void {
    Swal.fire({
      title: 'Central de alertas',
      text: this.summary() ? (this.summary()?.pendingAudit + ' pendência(s) de auditoria.') : 'Selecione uma empresa para consultar as pendências.',
      icon: 'info',
      confirmButtonColor: '#00a98f',
    });
  }
}
