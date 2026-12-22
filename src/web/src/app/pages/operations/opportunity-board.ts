import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, afterRenderEffect, computed, inject, signal, viewChild } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { errorsOf } from '../../core/entities';
import { TranslatePipe } from '../../core/t.pipe';
import { RouterLink } from '@angular/router';
import { formatDate, formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Button } from '../../ui/controls';
import { t } from '../../core/i18n';
import { selectOf, textOf } from '../../ui/events';

interface Stage {
  id: string;
  name: string | null;
  chance: number;
  outcome: number;
}

interface Card {
  id: string;
  code: string | null;
  name: string | null;
  partner: string | null;
  amount: number;
  currency: string | null;
  expectedClose: string | null;
  stageId: string;
  /** How many documents are linked to it, and its posted invoices less reversals, in its currency. */
  documents: number;
  invoiced: number;
}

/** Sums per currency, as "5,400.00 ALL · 200.00 EUR": cards in different currencies are never added together. */
export function sumsOf(cards: readonly { amount: number; currency: string | null }[], factor: (card: { amount: number; currency: string | null }) => number = () => 1): string {
  const sums = new Map<string, number>();
  for (const card of cards) {
    const key = card.currency ?? '';
    sums.set(key, (sums.get(key) ?? 0) + (card.amount || 0) * factor(card));
  }
  return [...sums.entries()].map(([currency, sum]) => `${formatNumber(sum)}${currency ? ' ' + currency : ''}`).join(' · ');
}

/** The pipeline: one column per stage. A person moves each opportunity by hand; a lost stage asks for the reason. */
@Component({
  selector: 'app-opportunity-board',
  imports: [TranslatePipe, Button, Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head">
      <h1>{{ 'Pipeline' | t }}</h1>
      <span class="spacer"></span>
      <div class="seg" role="group" [attr.aria-label]="'View' | t">
        <button type="button" class="on" aria-pressed="true">{{ 'Board' | t }}</button>
        <a [routerLink]="['/entities', 'opportunities']">{{ 'Table' | t }}</a>
      </div>
      <a uiButton variant="primary" [routerLink]="['/entities', 'opportunities']" [queryParams]="{ new: 1 }"><ui-icon name="plus" />{{ 'New opportunity' | t }}</a>
    </div>
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    <div #board class="board" [class.fade-left]="moreLeft()" [class.fade-right]="moreRight()" (scroll)="edges()">
      @for (column of columns(); track column.stage.id) {
        <section class="column">
          <header class="column-head">
            <div>
              <h2>{{ column.stage.name }} <span class="muted">{{ column.cards.length }} · {{ column.stage.chance }}%</span></h2>
              @if (column.cards.length) {
                <small class="figures">{{ column.value }}</small>
                <small class="figures muted">{{ 'weighted {0}' | t: column.weighted }}</small>
              }
            </div>
            <a uiButton variant="quiet" size="small" [iconOnly]="true" [routerLink]="['/entities', 'opportunities']" [queryParams]="{ new: 1, stage: column.stage.id }"
              [attr.aria-label]="t('New opportunity in {0}', column.stage.name ?? '')" [title]="t('New opportunity in {0}', column.stage.name ?? '')"><ui-icon name="plus" /></a>
          </header>
          @for (card of column.cards; track card.id) {
            <article class="card">
              <a class="name" [routerLink]="['/entities', 'opportunities']" [queryParams]="{ element: card.id }"><strong>{{ card.name }}</strong></a>
              <span>{{ card.partner }}</span>
              <span class="figures">{{ n(card.amount) }} {{ card.currency }}</span>
              @if (card.expectedClose) { <span class="muted">{{ date(card.expectedClose) }}</span> }
              <a class="docs" [routerLink]="['/entities', 'opportunities']" [queryParams]="{ element: card.id }">{{ '{0} documents' | t: card.documents }}@if (card.invoiced) { · {{ 'invoiced {0}' | t: n(card.invoiced) }} }</a>
              <select class="control stage" [attr.aria-label]="'Move to' | t" [value]="card.stageId" (change)="move(card, selectOf($event))">
                @for (s of stages(); track s.id) { <option [value]="s.id" [selected]="s.id === card.stageId">{{ s.name }}</option> }
              </select>
              @if (asking() === card.id) {
                <input [attr.aria-label]="'Reason it was lost' | t" [placeholder]="'Reason it was lost' | t" (change)="lost(card, textOf($event))" />
              }
            </article>
          } @empty {
            <p class="muted">{{ 'Nothing here.' | t }}</p>
          }
        </section>
      }
    </div>
  `,
  styles: `
    :host { display: block; padding: var(--space-5) var(--space-6); }
    .head { display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-3); margin-bottom: var(--space-4); }
    h1 { font-size: var(--title-l); }
    .spacer { flex: 1; }
    .seg { display: inline-flex; border: 1px solid var(--line); border-radius: var(--radius); overflow: hidden; }
    .seg > * { display: inline-flex; align-items: center; height: var(--control-h-s); padding: 0 var(--space-3); border: 0; background: var(--surface);
      color: var(--ink-2); font: inherit; text-decoration: none; cursor: pointer; }
    .seg > * + * { border-left: 1px solid var(--line); }
    .seg .on { background: var(--selected, var(--hover)); color: var(--ink); font-weight: 600; }
    .column-head { display: flex; align-items: flex-start; gap: var(--space-2); }
    .column-head > div { flex: 1; display: grid; gap: 2px; }
    .column-head small { font-size: var(--text-xs); }
    .name { color: inherit; text-decoration: none; } .name:hover { color: var(--link); }
    /* Columns share the width, then the board scrolls with a fade on the side that has more. */
    .board.fade-right { mask-image: linear-gradient(to right, #000 calc(100% - 32px), transparent); }
    .board.fade-left { mask-image: linear-gradient(to left, #000 calc(100% - 32px), transparent); }
    .board.fade-left.fade-right { mask-image: linear-gradient(to right, transparent, #000 32px, #000 calc(100% - 32px), transparent); }
    .docs { font-size: var(--text-xs); color: var(--muted); }
    .board { display: flex; gap: var(--space-3); overflow-x: auto; align-items: flex-start; padding-bottom: var(--space-2); }
    .column { flex: 1 0 230px; max-width: 360px; display: grid; gap: var(--space-2); padding: var(--space-3); border: 1px solid var(--line); border-radius: var(--radius-l); background: var(--surface); }
    h2 { margin: 0; font: 600 var(--title-s) / var(--line-title) var(--font-text); }
    h2 .muted { font: 400 var(--text-s) / var(--line-body) var(--font-text); }
    .control.stage { height: var(--control-h-s); padding: 0 var(--space-2); font-size: var(--text-s); }
    .card { display: grid; gap: var(--space-1); padding: var(--space-2); border: 1px solid var(--line); border-radius: var(--radius-s); }
    .muted { color: var(--muted); }
    .message { color: var(--critical); }
  `,
})
export class OpportunityBoard {
  protected readonly selectOf = selectOf;
  protected readonly textOf = textOf;
  private readonly http = inject(HttpClient);

  protected readonly n = formatNumber;
  protected readonly date = formatDate;
  protected readonly stages = signal<Stage[]>([]);
  private readonly cards = signal<Card[]>([]);
  protected readonly message = signal<string | null>(null);
  protected readonly asking = signal<string | null>(null);
  private target: string | null = null;
  protected readonly t = t;
  protected readonly columns = computed(() => this.stages().map(stage => {
    const cards = this.cards().filter(c => c.stageId === stage.id);
    return { stage, cards, value: sumsOf(cards), weighted: sumsOf(cards, () => (stage.chance ?? 0) / 100) };
  }));

  private readonly board = viewChild<ElementRef<HTMLElement>>('board');
  protected readonly moreLeft = signal(false);
  protected readonly moreRight = signal(false);

  constructor() {
    void this.load();
    afterRenderEffect(() => {
      this.columns();
      this.edges();
    });
  }

  protected edges(): void {
    const board = this.board()?.nativeElement;
    if (board) {
      this.moreLeft.set(board.scrollLeft > 1);
      this.moreRight.set(board.scrollLeft + board.clientWidth < board.scrollWidth - 1);
    }
  }

  private async load(): Promise<void> {
    try {
      const board = await firstValueFrom(this.http.get<{ stages: Stage[]; cards: Card[] }>('/api/v1/opportunities/board'));
      this.stages.set(board.stages);
      this.cards.set(board.cards);
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected async move(card: Card, select: HTMLSelectElement): Promise<void> {
    if (this.stages().find(s => s.id === select.value)?.outcome === 2) {
      this.target = select.value;
      this.asking.set(card.id);
      return;
    }
    await this.send(card, select.value, null);
  }

  protected async lost(card: Card, reason: string): Promise<void> {
    if (this.target && reason.trim()) {
      await this.send(card, this.target, reason);
    }
  }

  private async send(card: Card, stageId: string, lostReason: string | null): Promise<void> {
    this.message.set(null);
    this.asking.set(null);
    try {
      await firstValueFrom(this.http.put(`/api/v1/opportunities/${card.id}/stage`, { stageId, lostReason }));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
    await this.load();
  }
}
