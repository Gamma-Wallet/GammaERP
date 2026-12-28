import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { ConfigApi } from '../../core/config';
import { DocumentApi, Place } from '../../core/documents';
import { errorsOf } from '../../core/entities';
import { t } from '../../core/i18n';
import { Latest } from '../../core/latest';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Checkbox } from '../../ui/controls';
import { Toasts } from '../../ui/toast';

const MODEL = 'document-type-places';

/**
 * The branches of the cost centre tree a document type takes on one side, to tick. A ticked branch takes everything under it, places added later
 * too; none ticked: the side's own scope. Nothing shows for a side that is not a cost centre.
 */
@Component({
  selector: 'app-type-places',
  imports: [Button, Checkbox, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (message()) { <p class="message" role="alert">{{ message() }}</p> }
    @if (places().length) {
      <h4>{{ 'Places to choose from' | t }}</h4>
      <p class="muted">{{ 'Tick the branches this document type takes: each one brings everything under it, also what is added later. With none ticked, the row above decides.' | t }}</p>
      <ul>
        @for (place of places(); track place.id) {
          <li [style.padding-inline-start.px]="place.depth * 24">
            <ui-checkbox [checked]="ticked().has(place.id) || covered().has(place.id)" [disabled]="busy() || covered().has(place.id)" (checkedChange)="tick(place.id, $event)">{{ place.name }}
              <span class="code">{{ place.code }}</span></ui-checkbox>
          </li>
        }
      </ul>
      <div><button uiButton variant="primary" [disabled]="busy() || !changed()" (click)="save()">{{ 'Save' | t }}</button></div>
    }
  `,
  styles: `
    :host { display: grid; gap: var(--space-2); }
    h4, p, ul { margin: 0; }
    ul { max-width: 560px; max-height: 420px; padding: var(--space-2) var(--space-3); border: 1px solid var(--line); border-radius: var(--radius); overflow-y: auto; list-style: none; }
    /* The checkbox itself is hidden and placed absolutely: kept in its row, or focusing one below the fold scrolls the whole page. */
    li { position: relative; padding-block: var(--space-1); }
    .code { color: var(--muted); font-size: var(--text-s); }
    .message { color: var(--critical); }
  `,
})
export class TypePlaces {
  private readonly documents = inject(DocumentApi);
  private readonly config = inject(ConfigApi);
  private readonly toasts = inject(Toasts);
  private readonly loads = new Latest();

  readonly typeId = input.required<string>();
  readonly to = input(false);

  protected readonly places = signal<Place[]>([]);
  protected readonly ticked = signal<ReadonlySet<string>>(new Set());
  /** The saved ticks: the cost centre and its configuration row. */
  private readonly saved = signal<ReadonlyMap<string, string>>(new Map());
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);
  /** The places under a ticked one: theirs already. */
  protected readonly covered = computed(() => {
    const under = new Set<string>();
    // The list is in the tree's order, so a parent comes before what is under it.
    for (const p of this.places()) {
      if (p.idSup && (this.ticked().has(p.idSup) || under.has(p.idSup))) {
        under.add(p.id);
      }
    }
    return under;
  });
  protected readonly changed = computed(() => {
    const [ticked, saved] = [this.ticked(), this.saved()];
    return ticked.size !== saved.size || [...ticked].some(id => !saved.has(id));
  });

  constructor() {
    effect(() => {
      const [type, to] = [this.typeId(), this.to()];
      untracked(() => void this.load(type, to));
    });
  }

  private async load(type: string, to: boolean): Promise<void> {
    const current = this.loads.start();
    this.message.set(null);
    this.places.set([]);
    try {
      const [places, rows] = await Promise.all([this.documents.places(type, to, '', true), this.config.list(MODEL, { documentTypeId: type })]);
      if (!current()) {
        return;
      }
      this.saved.set(new Map(rows.filter(r => r['active'] !== false && r['isTo'] === to).map(r => [String(r['costCenterId']), r.id!])));
      this.ticked.set(new Set(this.saved().keys()));
      this.places.set(places);
    } catch (error) {
      if (current()) {
        this.message.set(errorsOf(error).message);
      }
    }
  }

  protected tick(id: string, on: boolean): void {
    this.ticked.update(all => {
      const next = new Set(all);
      if (on) {
        next.add(id);
      } else {
        next.delete(id);
      }
      return next;
    });
  }

  protected async save(): Promise<void> {
    const [type, to] = [this.typeId(), this.to()];
    // A tick under a ticked branch says nothing more: it goes.
    const wanted = new Set([...this.ticked()].filter(id => !this.covered().has(id)));
    const saved = this.saved();
    this.busy.set(true);
    try {
      for (const id of wanted) {
        if (!saved.has(id)) {
          await this.config.save(MODEL, { documentTypeId: type, isTo: to, costCenterId: id });
        }
      }
      for (const [id, row] of saved) {
        if (!wanted.has(id)) {
          await this.config.switchOff(MODEL, row);
        }
      }
      await this.load(type, to);
      this.toasts.good(t('Places saved.'));
    } catch (error) {
      await this.load(type, to);
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
