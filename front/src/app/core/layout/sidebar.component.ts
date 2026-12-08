import { FiscalPage } from '../../features/fiscal/fiscal-api.service';
import { Component, EventEmitter, Input, Output } from '@angular/core';

export type AppModule = 'catalog' | 'pricing' | FiscalPage;

@Component({
  selector: 'app-sidebar',
  template: `
    <aside class="sidebar">
      <div class="brand">
        <div class="brand-mark">UF</div>
        <div>
          <strong>UniFlowFiscalOne</strong>
          <span>Inteligencia fiscal</span>
        </div>
      </div>

      <nav class="menu" aria-label="Menu principal">
        <button type="button" aria-label="Inicio" [class.active]="activeModule === 'dashboard'" (click)="navigate.emit('dashboard')">
          <span class="menu-icon">IN</span>
          <span>Dashboard</span>
        </button>
        <button type="button" aria-label="Documentos Fiscais" [class.active]="activeModule === 'documents'" (click)="navigate.emit('documents')">
          <span class="menu-icon">DF</span>
          <span>Documentos Fiscais</span>
        </button>
        <button type="button" aria-label="Apuracao" [class.active]="activeModule === 'simulation'" (click)="navigate.emit('simulation')">
          <span class="menu-icon">AP</span>
          <span>Simulador tributário</span>
        </button>
        <button type="button" aria-label="Creditos" [class.active]="activeModule === 'credits'" (click)="navigate.emit('credits')">
          <span class="menu-icon">CR</span>
          <span>Creditos</span>
        </button>

        <div class="menu-parent" [class.active]="activeModule === 'catalog'" [class.expanded]="isExpanded('catalog')">
          <button
            type="button"
            [attr.aria-expanded]="isExpanded('catalog')"
            aria-controls="catalog-submenu"
            aria-label="Produtos e Servicos"
            (click)="toggleMenu('catalog')"
          >
            <span class="menu-icon">PS</span>
            <span>Produtos e Servicos</span>
            <span class="chevron">v</span>
          </button>
          @if (isExpanded('catalog')) {
          <div id="catalog-submenu" class="submenu">
            <button type="button" [class.active]="activeModule === 'catalog'" (click)="openCatalog.emit('Product')">Produtos</button>
            <button type="button" (click)="openCatalog.emit('Service')">Serviços</button>
            <button type="button" (click)="openCatalog.emit('All')">Categorias</button>
            <button type="button" (click)="openCatalog.emit('All')">Histórico de Custos</button>
          </div>
          }
        </div>

        <div class="menu-parent" [class.active]="activeModule === 'pricing'" [class.expanded]="isExpanded('pricing')">
          <button
            type="button"
            [attr.aria-expanded]="isExpanded('pricing')"
            aria-controls="pricing-submenu"
            aria-label="Formacao de Preco"
            (click)="toggleMenu('pricing')"
          >
            <span class="menu-icon">FP</span>
            <span>Formacao de Preco</span>
            <span class="chevron">v</span>
          </button>
          @if (isExpanded('pricing')) {
          <div id="pricing-submenu" class="submenu">
            <button type="button" [class.active]="activeModule === 'pricing'" (click)="navigate.emit('pricing')">Produtos</button>
            <button type="button" (click)="navigate.emit('simulation')">Simulações</button>
            <button type="button" (click)="navigate.emit('reports')">Tabelas de Preço</button>
            <button type="button" (click)="navigate.emit('rules')">Regras Tributárias</button>
            <button type="button" (click)="navigate.emit('settings')">Canais e Políticas</button>
            <button type="button" (click)="navigate.emit('reports')">Histórico</button>
          </div>
          }
        </div>

        <button type="button" aria-label="Reforma Tributaria" [class.active]="activeModule === 'reform'" (click)="navigate.emit('reform')">
          <span class="menu-icon">RT</span>
          <span>Reforma Tributaria</span>
        </button>
        <button type="button" aria-label="Auditoria" [class.active]="activeModule === 'audit'" (click)="navigate.emit('audit')">
          <span class="menu-icon">AU</span>
          <span>Auditoria</span>
        </button>
        <button type="button" aria-label="Relatorios" [class.active]="activeModule === 'reports'" (click)="navigate.emit('reports')">
          <span class="menu-icon">RE</span>
          <span>Relatorios</span>
        </button>
        <button type="button" aria-label="Configuracoes" [class.active]="activeModule === 'settings'" (click)="navigate.emit('settings')">
          <span class="menu-icon">CO</span>
          <span>Configuracoes</span>
        </button>
      </nav>

      <div class="assistant-card">
        <span class="spark">AI</span>
        <button type="button" class="ghost-button" (click)="navigate.emit('assistant')">Assistente fiscal</button>
        <p>Insights que aumentam sua margem.</p>
      </div>

      <small>UniFlow FiscalOne v1.0.0</small>
    </aside>
  `,
})
export class SidebarComponent {
  @Input() activeModule: AppModule = 'catalog';
  @Output() openCatalog = new EventEmitter<'Product' | 'Service' | 'All'>();
  @Output() navigate = new EventEmitter<AppModule>();

  protected expandedMenus = new Set<AppModule>();

  protected isExpanded(module: AppModule): boolean {
    return this.expandedMenus.has(module);
  }

  protected toggleMenu(module: AppModule): void {
    if (this.expandedMenus.has(module)) {
      this.expandedMenus.delete(module);
      return;
    }

    this.expandedMenus.add(module);
  }
}
