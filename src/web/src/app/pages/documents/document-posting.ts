import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { PostingRow } from '../../core/documents';
import { t } from '../../core/i18n';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Status } from '../../ui/status';
import { Column, Table } from '../../ui/table';

/** A document's Posting tab: the entries posting would write (or wrote), one group per chart with its totals and whether it balances. */
@Component({
  selector: 'app-document-posting',
  imports: [TranslatePipe, Button, Icon, Status, Table],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (neverPosted()) {
      <p class="muted">{{ 'Posting books nothing: it only makes the document final.' | t }}</p>
    } @else if (needsSave()) {
      <div class="empty-step">
        <p>{{ 'The preview is worked out from the saved draft. Save it first: it stays a draft, nothing is posted.' | t }}</p>
        <button uiButton variant="primary" [disabled]="busy()" (click)="saveAndPreview.emit()"><ui-icon name="eye" />{{ 'Save and preview' | t }}</button>
      </div>
    } @else if (rows() === null) {
      <p class="muted">{{ 'Loading…' | t }}</p>
    } @else {
      <p class="muted">{{ posted() ? ('The entries this document wrote, per chart.' | t) : ('What posting would write, per chart: nothing is booked until you post.' | t) }}</p>
      @for (group of groups(); track group.key) {
        <section class="chart-group">
          <div class="chart-h">
            <h3>{{ group.name }}</h3>
            @if (group.balanced) { <ui-status kind="good">{{ 'Balanced' | t }}</ui-status> } @else { <ui-status kind="serious">{{ 'Not balanced' | t }}</ui-status> }
          </div>
          <ui-table class="preview" [columns]="columns" [rows]="group.rows" [pageSize]="1000" [footer]="group.footer" [ariaLabel]="group.name" />
        </section>
      } @empty {
        <p class="muted">{{ 'Posting writes no entries for this document.' | t }}</p>
      }
    }
  `,
  styles: `
    // Its parts sit straight in the editor's grid, as they did before the split.
    :host { display: contents; }
    p { margin: 0; }
    .empty-step {
      display: grid;
      justify-items: start;
      gap: var(--space-3);
      padding: var(--space-5);
      border: 1px dashed var(--line);
      border-radius: var(--radius-l);
    }

    .chart-group {
      display: grid;
      gap: var(--space-2);
    }

    .chart-h {
      display: flex;
      align-items: center;
      gap: var(--space-3);

      h3 {
        font-size: var(--text-l);
        font-weight: 600;
      }
    }

    .preview {
      max-height: 520px;
    }
  `,
})
export class DocumentPosting {
  /** The entries, or null while they load. */
  readonly rows = input<PostingRow[] | null>(null);
  /** A type that is never posted: posting only makes it final. */
  readonly neverPosted = input(false);
  /** A new or changed draft: the preview is worked out from the saved one, so it is saved first. */
  readonly needsSave = input(false);
  readonly busy = input(false);
  readonly posted = input(false);
  readonly saveAndPreview = output<void>();

  protected readonly columns: Column<PostingRow & { id: string }>[] = [
    { key: 'line', label: t('Line'), width: '70px' },
    { key: 'account', label: t('Account'), width: '110px' },
    { key: 'accountName', label: t('Name') },
    { key: 'costCenter', label: t('Cost centre'), width: '180px' },
    { key: 'debit', label: t('Debit'), format: 'number', width: '130px' },
    { key: 'credit', label: t('Credit'), format: 'number', width: '130px' },
  ];

  /** One group per chart (the state chart, IFRS, the group's), each with its totals and whether it balances. */
  protected readonly groups = computed(() => {
    const groups = new Map<string, { key: string; name: string; rows: (PostingRow & { id: string })[]; debit: number; credit: number }>();
    (this.rows() ?? []).forEach((r, i) => {
      const row = { ...r, id: String(i) };
      const key = row.chartCategoryId ?? '-';
      const group = groups.get(key) ?? { key, name: row.chartName ?? t('Chart of accounts'), rows: [], debit: 0, credit: 0 };
      group.rows.push(row);
      group.debit += row.debit;
      group.credit += row.credit;
      groups.set(key, group);
    });
    return [...groups.values()].map(g => ({
      ...g,
      balanced: Math.abs(g.debit - g.credit) < 0.005,
      footer: { accountName: t('Total'), debit: formatNumber(g.debit), credit: formatNumber(g.credit) },
    }));
  });
}
