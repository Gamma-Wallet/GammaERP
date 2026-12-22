import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { DocumentData, MadeDocument } from '../../core/documents';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { Icon } from '../../ui/icon';

/** A document's Links tab: the document it reverses, the ones it was created from and the ones made from it. */
@Component({
  selector: 'app-document-links',
  imports: [TranslatePipe, Button, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ul class="links">
      @if (document().reversedDocumentId) {
        <li><button uiButton variant="quiet" (click)="go.emit(document().reversedDocumentId)"><ui-icon name="undo" />{{ 'Reverses {0}' | t: (document().reversedDocumentCode) }}</button></li>
      }
      @for (source of sources(); track source.id) {
        <li><button uiButton variant="quiet" (click)="openMade.emit(source)"><ui-icon name="file-text" />{{ 'Created from {0}' | t: (source.type + ' ' + (source.code ?? '')) }}{{ source.posted ? '' : ' (' + ('draft' | t) + ')' }}</button></li>
      } @empty {
        @for (source of document().createdFromIds; track source) {
          <li><button uiButton variant="quiet" (click)="go.emit(source)"><ui-icon name="file-text" />{{ 'Created from a document' | t }}</button></li>
        }
      }
      @for (m of made(); track m.id) {
        <li><button uiButton variant="quiet" (click)="openMade.emit(m)"><ui-icon name="file-text" />{{ m.type }} {{ m.code }}{{ m.posted ? '' : ' (' + ('draft' | t) + ')' }}<span class="muted">{{ 'made from this one' | t }}</span></button></li>
      }
    </ul>
  `,
  styles: `
    .links {
      display: grid;
      gap: var(--space-2);
      margin: 0;
      padding: 0;
      list-style: none;

      .muted {
        margin-left: var(--space-2);
      }
    }
  `,
})
export class DocumentLinks {
  readonly document = input.required<DocumentData>();
  readonly sources = input<MadeDocument[]>([]);
  readonly made = input<MadeDocument[]>([]);
  /** Open a document by its id. */
  readonly go = output<string | null>();
  readonly openMade = output<MadeDocument>();
}
