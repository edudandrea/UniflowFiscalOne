import { FiscalCompany } from '../../features/fiscal/fiscal-api.service';
import { Component, EventEmitter, Input, Output } from '@angular/core';

@Component({
  selector: 'app-topbar',
  styles: ['select { border: 0; background: transparent; color: inherit; font-weight: 700; max-width: 180px; }'],
  template: `
    <header class="topbar">
      <label class="search">
        <span aria-hidden="true">Q</span>
        <input type="search" placeholder="Buscar produtos, NCM, CFOP, clientes, simulacoes..." />
      </label>

      <div class="company-switcher">
        <select aria-label="Empresa" [value]="company?.id ?? ''" (change)="companyChange.emit($any($event.target).value)">
          <option value="">Selecione uma empresa</option>
          @for (item of companies; track item.id) {
            <option [value]="item.id" [selected]="item.id === company?.id">{{ item.name }}</option>
          }
        </select>
        <span>{{ company?.taxId || 'CNPJ não informado' }}</span>
      </div>

      <button type="button" class="icon-button" (click)="notice.emit()" aria-label="Notificacoes">
        <span>!</span>
      </button>
      <button type="button" class="icon-button has-alert" aria-label="Mensagens">
        <span>?</span>
      </button>
      <button type="button" class="avatar" aria-label="Perfil do usuario">ED</button>
      <div class="user">
        <strong>Eduardo D'Arcorea</strong>
        <span>Perfil executivo</span>
      </div>
    </header>
  `,
})
export class TopbarComponent {
  @Input() companies: FiscalCompany[] = [];
  @Input() company: FiscalCompany | null = null;
  @Output() companyChange = new EventEmitter<string>();
  @Output() notice = new EventEmitter<void>();
}
