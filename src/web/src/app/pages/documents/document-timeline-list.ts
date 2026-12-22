import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { TranslatePipe } from '../../core/t.pipe';
import { formatDate } from '../../ui/format';
import { TimelineEvent } from './document-timeline';

/** Who changed what on a document, newest first: the History tab and the Activity panel. */
@Component({
  selector: 'app-document-timeline-list',
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ul class="timeline">
      @for (e of events(); track e.key) {
        <li>
          <span class="who">{{ e.by ?? ('Someone' | t) }}</span> {{ e.text }}
          @for (c of e.changes; track c.field) {
            <div class="diff">{{ c.field }}: <s>{{ c.before }}</s> → <ins>{{ c.after }}</ins></div>
          }
          <div class="when">{{ when(e.on) }}</div>
        </li>
      } @empty {
        <li class="none">{{ 'No changes recorded yet.' | t }}</li>
      }
    </ul>
  `,
  styles: `
    .timeline {
      margin: 0;
      padding: 0;
      list-style: none;

      li {
        position: relative;
        padding: 0 0 16px 22px;
        font-size: var(--text-s);

        &::before {
          content: '';
          position: absolute;
          left: 5px;
          top: 6px;
          width: 8px;
          height: 8px;
          border-radius: 50%;
          background: var(--link);
        }

        &::after {
          content: '';
          position: absolute;
          left: 8.5px;
          top: 16px;
          bottom: 0;
          width: 1px;
          background: var(--line);
        }

        &:last-child::after {
          display: none;
        }

        &.none {
          color: var(--muted);

          &::before {
            background: var(--line);
          }
        }
      }

      .who {
        font-weight: 600;
      }

      .diff {
        color: var(--ink-2);
        font-variant-numeric: tabular-nums;

        s {
          color: var(--muted);
        }

        ins {
          text-decoration: none;
          font-weight: 600;
        }
      }

      .when {
        color: var(--muted);
        font-size: var(--text-xs);
      }
    }
  `,
})
export class DocumentTimelineList {
  readonly events = input<readonly TimelineEvent[]>([]);

  protected when(value: string | null | undefined): string {
    return formatDate(value, true);
  }
}
