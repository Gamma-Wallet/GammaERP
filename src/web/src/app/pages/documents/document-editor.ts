import { DateInput } from '../../ui/date-input';
import { Latest } from '../../core/latest';
import { HttpClient } from '@angular/common/http';
import { OperationsApi } from '../../core/operations';
import { downloadSepa } from '../../core/sepa';
import { PropertyFile } from '../../ui/property-form';
import { registerOptions } from '../operations/register-options';
import { TranslatePipe } from '../../core/t.pipe';
import { ContractBillingPlan } from './contract-billing';
import { inSentence, t } from '../../core/i18n';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { NgTemplateOutlet } from '@angular/common';
import { itemsOf } from '../../core/menu';
import { TimelineEvent, timelineOf } from './document-timeline';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { balanceLcu, blankDocument, dayOf, ledgerOf, localToday, DocumentApi, DocumentChanges, DocumentData, DocumentFlow, DocumentForm, EInvoiceState, MadeDocument, OpenAmount, PostingRow, Side } from '../../core/documents';
import { ElementType, EntityApi, errorsOf } from '../../core/entities';
import { SessionService } from '../../core/session';
import { Button, Field, Input } from '../../ui/controls';
import { Dialogs } from '../../ui/dialog';
import { formatDate, formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { LookupSearch, PropertyForm } from '../../ui/property-form';
import { Property, PropertyKind } from '../../ui/property-form.logic';
import { Select, SelectOption } from '../../ui/select';
import { Status } from '../../ui/status';
import { Tab, Tabs } from '../../ui/tabs';
import { Toasts } from '../../ui/toast';
import { EmailDialog, EmailResult, RepeatDialog, RepeatResult, ReverseData, ReverseDialog, ReverseResult } from './document-dialogs';
import { LineDraft, LineGrid, draftOf, totalsOf } from './line-grid';
import { COST_CENTERS, sideLabel, sideOptions } from './side-options';
import { SheetGrid } from './sheet-grid';
import { DocumentLinks } from './document-links';
import { DocumentPosting } from './document-posting';
import { DocumentTimelineList } from './document-timeline-list';
import { textOf } from '../../ui/events';
import { orElse, reportPartFailed } from '../../core/async';

/** The document as the API takes it: its lines without the screen's own fields. */
export function documentToSave(document: DocumentData, lines: readonly LineDraft[]): Partial<DocumentData> {
  return { ...document, transactions: lines.map(({ key: _key, units: _units, ...line }) => line) };
}

/**
 * One document: its header (number, dates, from / to with their live balance, their number, payment method, currency), its
 * lines, totals and actions. A draft is held while it is open, so no one else changes it; a posted document is read only, corrected by a
 * reversal.
 */
@Component({
  selector: 'app-document-editor',
  imports: [NgTemplateOutlet, DateInput, TranslatePipe, ContractBillingPlan, Button, CdkMenu, CdkMenuItem, CdkMenuTrigger, Field, Icon, Input, LineGrid, PropertyForm, Select, SheetGrid, Status, Tabs, DocumentPosting, DocumentLinks, DocumentTimelineList],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './document-editor.html',
  styleUrls: ['./document-editor-head.scss', './document-editor.scss'],
  host: { '[class.read-only]': 'readOnly()', '(window:beforeunload)': 'beforeUnload($event)', '(document:keydown)': 'shortcut($event)' },
})
export class DocumentEditor {
  protected readonly textOf = textOf;
  protected readonly t = t;
  protected asSide(value: unknown): 'from' | 'to' { return value === 'to' ? 'to' : 'from'; }
  private readonly api = inject(DocumentApi);
  private readonly http = inject(HttpClient);
  private readonly entities = inject(EntityApi);
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);
  private readonly dialogs = inject(Dialogs);
  private readonly toasts = inject(Toasts);

  readonly category = input.required<string>();
  /** A saved document's id (documents/:category/:id). */
  readonly id = input<string | null>(null);
  /** A new document's type (documents/:category/new/:type). */
  readonly type = input<string | null>(null);
  /** What a new document starts with when a bank statement line opens it (query parameters). */
  readonly fromId = input<string | null>(null);
  readonly fromName = input<string | null>(null);
  readonly toId = input<string | null>(null);
  readonly toName = input<string | null>(null);
  readonly bankDate = input<string | null>(null);
  readonly bankLine = input<string | null>(null);
  /** The bank statement line this new document is written for: it is matched to it once posted. */
  readonly bankLineId = input<string | null>(null);

  protected readonly form = signal<DocumentForm | null>(null);
  protected readonly document = signal<DocumentData | null>(null);
  protected readonly lines = signal<LineDraft[]>([]);
  protected readonly errors = signal<Record<string, string | undefined>>({});
  private readonly files = inject(OperationsApi);
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly dirty = signal(false);

  /** For the route's guard: changes not saved yet. */
  hasUnsavedChanges(): boolean {
    return this.dirty() && !this.readOnly();
  }

  /** Closing or reloading the tab with unsaved changes: the browser asks. */
  protected beforeUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsavedChanges()) {
      event.preventDefault();
    }
  }
  protected readonly heldByOther = signal(false);
  private readonly holding = signal<string | null>(null);
  protected readonly neighbours = signal<{ previous: string | null; next: string | null }>({ previous: null, next: null });
  protected readonly tab = signal<string | null>('lines');
  protected readonly preview = signal<PostingRow[] | null>(null);
  /** E-invoicing: null when the document can't go to a network. */
  protected readonly einvoice = signal<EInvoiceState | null>(null);
  protected readonly sideLabel = sideLabel;
  protected readonly sideOptions = signal<{ from: SelectOption[]; to: SelectOption[] }>({ from: [], to: [] });
  protected readonly balances = signal<{ from: number | null; to: number | null }>({ from: null, to: null });
  protected readonly currencyId = signal<string | null>(null);
  /** The document's rate: the day's unless someone typed one; only a foreign currency has one. */
  protected readonly rate = signal('');
  protected readonly noRate = signal(false);
  protected readonly foreign = computed(() => !!this.currencyId() && this.form()?.currencies.find(c => c.id === this.currencyId())?.isBase === false);
  private rateTyped = false;
  private readonly grid = viewChild(LineGrid);

  protected readonly readOnly = computed(() => {
    const document = this.document();
    const form = this.form();
    return !document || !form || document.posted || form.isReversal || this.heldByOther();
  });
  protected readonly isNew = computed(() => !this.document()?.id);
  protected readonly title = computed(() => {
    const document = this.document();
    const form = this.form();
    // "FSHM-0007 · Sales invoice, goods"; before saving "New sales invoice, goods".
    return document?.code ? `${document.code} · ${form?.name ?? ''}` : t('New {0}', inSentence(form?.name ?? t('document')));
  });
  protected readonly state = computed(() => {
    const document = this.document();
    // A reversal carries the number of the document it reverses (reversedDocumentCode).
    return !document ? null : document.reversedDocumentCode ? 'reversal' : document.posted ? 'posted' : document.id ? 'draft' : 'new';
  });
  protected readonly partnerId = computed(() => {
    const form = this.form();
    const document = this.document();
    return form?.to?.table === 'tbl_partner' ? (document?.toId ?? null) : form?.from?.table === 'tbl_partner' || form?.from?.table === 'tbl_employee' ? (document?.fromId ?? null) : null;
  });
  protected readonly totals = computed(() => {
    const rates = new Map((this.form()?.vatGroups ?? []).map(v => [v.id, v.rate]));
    const signs = new Map((this.form()?.lineKinds ?? []).map(k => [k.transactionTypeId, k.totalSign ?? 1]));
    return totalsOf(this.lines(), id => (id && rates.get(id)) || 0, type => signs.get(type) ?? 1);
  });
  protected readonly paymentOptions = computed<SelectOption<string | null>[]>(() =>
    [{ value: null, label: '—' }, ...(this.form()?.paymentMethods ?? []).filter(m => !this.allowedMethods() || this.allowedMethods()!.includes(m.id) || m.id === this.document()?.paymentMethodId)
      .map(m => ({ value: m.id as string | null, label: m.name, hint: m.code ?? undefined }))]);
  /** The methods the cost centre the money goes into offers (the To side when it is a cost centre, else the From side); null: every method. */
  private readonly allowedMethods = signal<string[] | null>(null);
  private readonly moneyPlace = computed(() => {
    const [form, document] = [this.form(), this.document()];
    return form?.to?.table === 'tbl_cost_center' && document?.toId ? document.toId : form?.from?.table === 'tbl_cost_center' && document?.fromId ? document.fromId : null;
  });
  private readonly loadAllowedMethods = effect(() => {
    const place = this.moneyPlace();
    untracked(() => {
      this.allowedMethods.set(null);
      if (place && this.form()?.paymentMethods?.length) {
        const current = this.methodLoads.start();
        void this.api.methodsAt(place).then(ids => current() && this.allowedMethods.set(ids)).catch(reportPartFailed);
      }
    });
  });
  private readonly methodLoads = new Latest();
  private readonly loads = new Latest();
  protected readonly currencyOptions = computed<SelectOption[]>(() =>
    (this.form()?.currencies ?? []).map(c => ({ value: c.id, label: c.code ?? c.name, hint: c.isBase ? 'own currency' : undefined })));
  /** The document type's own properties (contract dates, carrier and so on). */
  protected readonly properties = signal<Property[]>([]);
  protected readonly lookups = signal<Record<string, SelectOption[]>>({});
  private readonly propertyForm = viewChild(PropertyForm);
  /** The header card's tabs when the type has properties: the header's fields, or the type's own fields. */
  protected readonly headTab = signal<string | null>('header');
  protected readonly headTabs = computed<Tab[]>(() => [{ id: 'header', label: t('Header') }, { id: 'properties', label: t('Properties'), count: this.properties().length }]);
  /** A posted document that is not itself a reversal is reversed; the rest of reversal is unchanged. */
  protected readonly canReverse = computed(() => !!this.document()?.posted && !this.document()?.archiveReference && !this.form()?.isReversal && this.form()?.hasReversal !== false);
  /** What this document may make, and what was made from it. */
  protected readonly flows = signal<DocumentFlow[]>([]);
  protected readonly opportunities = signal<SelectOption[]>([]);
  protected readonly made = signal<MadeDocument[]>([]);
  /** The documents this one was made from, named. */
  protected readonly sources = signal<MadeDocument[]>([]);
  /** The journal types under this document's type: it is a sheet, its rows journals, when it has lines of none of its own. */
  protected readonly journalTypes = signal<ElementType[]>([]);
  /** What posting does on a type that books nothing (offers, contracts, orders). */
  /** A contract's billing plan, saved with the contract. */
  private readonly billingPlan = viewChild(ContractBillingPlan);
  protected readonly journals = signal<DocumentData[]>([]);
  protected readonly rowCount = signal(0);
  protected readonly isSheet = computed(() => this.journalTypes().length > 0 && !this.form()?.lineKinds.length);
  private readonly sheetGrid = viewChild(SheetGrid);
  protected readonly tabs = computed<Tab[]>(() => {
    const tabs: Tab[] = [{ id: 'lines', label: t('Lines'), count: this.isSheet() ? this.rowCount() : this.lines().length }];
    tabs.push({ id: 'posting', label: t('Posting') });
    if (!this.isNew()) {
      tabs.push({ id: 'history', label: t('History') });
      const links = this.linkCount();
      if (links) {
        tabs.push({ id: 'links', label: t('Linked documents'), count: links });
      }
    }
    return tabs;
  });
  protected readonly bookNothing = t('Posting books nothing: it only makes the document final.');
  protected readonly linkCount = computed(() => {
    const d = this.document();
    return (d?.reversedDocumentId ? 1 : 0) + Math.max(this.sources().length, d?.createdFromIds.length ?? 0) + this.made().length;
  });

  /** Who changed what: loaded with a saved document, shown in History and in the Activity panel. */
  protected readonly changes = signal<DocumentChanges | null>(null);
  protected readonly timeline = computed<TimelineEvent[]>(() => {
    const changes = this.changes();
    const methods = new Map((this.form()?.paymentMethods ?? []).map(m => [m.id, m.name ?? m.code ?? m.id]));
    return changes ? timelineOf(changes, id => methods.get(id) ?? id) : [];
  });
  /** What is still open on the invoice: undefined until read, null when it holds no open item. */
  protected readonly open = signal<OpenAmount | null | undefined>(undefined);
  protected readonly activity = signal(this.restoreActivity());

  /** The record's steps: Draft, Posted, then sent to the e-invoice network when the company has one, then Paid when it holds an open item. */
  protected readonly steps = computed(() => {
    const document = this.document();
    const form = this.form();
    if (!document || !form) {
      return [];
    }
    const e = this.einvoice();
    const steps: { key: string; label: string; done: boolean }[] = [
      { key: 'draft', label: t('Draft'), done: true },
      { key: 'posted', label: t('Posted'), done: document.posted },
    ];
    if (e?.enabled || e?.sent) {
      steps.push({ key: 'sent', label: t('Sent to {0}', e.network ?? ''), done: !!e.sent?.externalId });
    }
    // Whether a bill brought in from the system used before was paid stands in the opening balances, not here.
    if (form.holdsOpenItem && !form.isReversal && !document.archiveReference) {
      const open = this.open();
      steps.push({ key: 'paid', label: t('Paid'), done: document.posted && (!!e?.sent?.paymentId || (open !== undefined && (open === null || open.open === 0))) });
    }
    // The current step is the last one reached: Draft, then Posted, then Sent / Paid.
    const current = steps.map(s => s.done).lastIndexOf(true);
    return steps.map((s, i) => ({ ...s, current: i === current }));
  });
  protected readonly stateLabel = computed(() => this.steps().find(s => s.current)?.label ?? this.steps().at(-1)?.label ?? '');

  /** The side a person picks first (the partner or the employee), and the other one (usually the cost centre, the workplace). */
  protected readonly firstSide = computed<'from' | 'to'>(() => {
    const [from, to] = [this.form()?.from?.table, this.form()?.to?.table];
    return (from === 'tbl_partner' && to !== 'tbl_partner') || (from === 'tbl_employee' && to === 'tbl_cost_center') ? 'from' : 'to';
  });
  protected readonly secondSide = computed<'from' | 'to'>(() => (this.firstSide() === 'to' ? 'from' : 'to'));

  /** The list this document belongs to, named as in the menu. */
  protected readonly listName = computed(() =>
    itemsOf(this.session.menu()).find(n => n.documentCategoryId === this.category())?.name ?? t('List'));

  /** The key facts under the title: the partner, the total, when it is due, the partner's balance, the workplace. */
  protected readonly facts = computed(() => {
    const document = this.document();
    const form = this.form();
    if (!document || !form) {
      return [];
    }
    const first = this.firstSide();
    const side = form[first];
    const facts: { label: string; value: string }[] = [];
    const name = first === 'to' ? document.toName : document.fromName;
    if (side && name) facts.push({ label: side.name ?? (first === 'to' ? t('To') : t('From')), value: name });
    facts.push({ label: t('Total'), value: `${formatNumber(this.totals().total)} ${this.currencyCode()}`.trim() });
    const due = document.dueDate ?? this.open()?.dueDate ?? null;
    if (form.holdsOpenItem && due) facts.push({ label: t('Due'), value: formatDate(due) });
    const open = this.open();
    if (document.posted && open) facts.push({ label: t('Still open'), value: formatNumber(open.open) });
    const balance = this.balances()[first];
    if (balance !== null) facts.push({ label: t('Balance'), value: formatNumber(balance) });
    facts.push({ label: t('Workplace'), value: this.session.place()?.name ?? '' });
    return facts;
  });
  protected readonly currencyCode = computed(() => this.form()?.currencies.find(c => c.id === this.currencyId())?.code ?? '');

  constructor() {
    void this.entities.lookupScopes().then(scopes => registerOptions(this.entities, scopes, 'tbl_opportunity')).then(options => this.opportunities.set(options)).catch(reportPartFailed);
    effect(() => {
      const id = this.id();
      const type = this.type();
      untracked(() => void this.load(id, type));
    });
    inject(DestroyRef).onDestroy(() => this.release());
  }

  private async load(id: string | null, type: string | null): Promise<void> {
    const current = this.loads.start();
    this.release();
    this.message.set(null);
    this.errors.set({});
    this.preview.set(null);
    this.changes.set(null);
    this.open.set(undefined);
    this.tab.set('lines');
    this.heldByOther.set(false);
    this.dirty.set(false);
    try {
      if (id) {
        const document = await this.api.get(id);
        const form = await this.api.form(document.typeId);
        if (!current()) {
          return;
        }
        this.form.set(form);
        this.setDocument(document);
        await this.loadSheet(document.typeId, id, document.categoryIds[0] ?? this.category(), current);
        await this.loadProperties(document.typeId, current);
        await this.loadFlows(id, current);
        const neighbours = await this.api.neighbours(id);
        if (!current()) {
          return;
        }
        this.neighbours.set(neighbours);
        void this.loadRecord(id, current);
        await this.holdIfDraft(document, current);
      } else if (type) {
        const form = await this.api.form(type);
        if (!current()) {
          return;
        }
        this.form.set(form);
        const base = form.currencies.find(c => c.isBase)?.id ?? null;
        this.currencyId.set(base);
        const blank = blankDocument(type, this.category());
        const date = this.bankDate();
        this.document.set({ ...blank, fromId: this.fromId(), fromName: this.fromName(), toId: this.toId(), toName: this.toName(), postingDate: date ?? blank.postingDate, documentDate: date ?? blank.documentDate });
        this.lines.set([]);
        await this.loadSheet(type, null, this.category(), current);
        await this.loadProperties(type, current);
        if (!current()) {
          return;
        }
        this.flows.set([]);
        this.made.set([]);
        this.sources.set([]);
        this.neighbours.set({ previous: null, next: null });
      }
      void this.loadSides();
    } catch (error) {
      if (current()) {
        this.message.set(errorsOf(error).message);
      }
    }
  }

  /** The document's history and what is still open on it (read only: neither changes anything). */
  private async loadRecord(id: string, current: () => boolean = () => true): Promise<void> {
    const [changes, open] = await Promise.all([
      this.api.changes(id).catch(orElse(null)),
      this.form()?.holdsOpenItem && this.document()?.posted && !this.document()?.archiveReference ? this.api.openAmount(id).catch(orElse(undefined)) : Promise.resolve(null),
    ]);
    if (current()) {
      this.changes.set(changes);
      this.open.set(open);
    }
  }

  protected toggleActivity(): void {
    this.activity.set(!this.activity());
    try {
      localStorage.setItem('gamma-erp.activity', this.activity() ? '1' : '0');
    } catch {
      // Remembering is a convenience only.
    }
  }

  private restoreActivity(): boolean {
    try {
      return localStorage.getItem('gamma-erp.activity') !== '0';
    } catch {
      return true;
    }
  }

  /**
   * The record's keys: Ctrl+S saves, Ctrl+Enter adds a line, Alt+← and Alt+→ open the previous and next document. A posted document is
   * read only: only the arrows work on it.
   */
  protected shortcut(event: KeyboardEvent): void {
    if (document.querySelector('.cdk-overlay-container .dialog-panel')) {
      return;
    }
    const ctrl = event.ctrlKey || event.metaKey;
    if (ctrl && (event.key === 's' || event.key === 'S')) {
      event.preventDefault();
      if (!this.readOnly() && !this.busy()) void this.save();
    } else if (ctrl && event.key === 'Enter' && !this.readOnly() && this.tab() === 'lines') {
      event.preventDefault();
      this.grid()?.addDefault();
    } else if (event.altKey && !ctrl && (event.key === 'ArrowLeft' || event.key === 'ArrowRight') && !this.isNew()) {
      event.preventDefault();
      this.go(event.key === 'ArrowLeft' ? this.neighbours().previous : this.neighbours().next);
    }
  }

  /** Preview posting: the entries posting would write, per chart. A draft with changes is saved first; it stays a draft. */
  protected async previewPosting(): Promise<void> {
    if (!this.readOnly() && (this.dirty() || this.isNew()) && !(await this.save())) {
      return;
    }
    this.preview.set(null);
    await this.showTab('posting');
  }

  /** Post, then open the printout. */
  protected async postAndPrint(): Promise<void> {
    await this.post();
    if (this.document()?.posted) {
      await this.print();
    }
  }

  private async loadProperties(type: string, current: () => boolean = () => true): Promise<void> {
    const properties = ((await this.api.types()).find(t => t.id === type)?.properties ?? []).filter(p => p.active !== false) as Property[];
    if (!current()) {
      return;
    }
    this.properties.set(properties);
    const scopes = [...new Set(properties.filter(p => p.kind === PropertyKind.Lookup && p.elementsId).map(p => p.elementsId!))];
    await Promise.all(scopes.map(scope => this.findLookup(scope, '')));
  }

  private async findLookup(scope: string, query: string): Promise<void> {
    const page = await this.entities.lookup(scope, query, 50).catch(error => (reportPartFailed(error), ({ items: [] })));
    this.lookups.update(all => ({ ...all, [scope]: page.items.map(o => ({ value: o.id, label: o.name || o.code || o.id, hint: o.code ?? undefined })) }));
  }

  protected onLookupSearch(search: LookupSearch): void {
    if (search.property.elementsId) {
      void this.findLookup(search.property.elementsId, search.query);
    }
  }

  private async loadFlows(id: string, current: () => boolean = () => true): Promise<void> {
    const [flows, made, sources] = await Promise.all([this.api.flows(id), this.api.made(id), this.api.sources(id)]);
    if (!current()) {
      return;
    }
    // A once-only flow whose document is made is left out of Generate: Linked documents shows it.
    this.flows.set(flows.filter(f => !f.made));
    this.made.set(made);
    this.sources.set(sources);
  }

  protected openMade(document: MadeDocument): void {
    void this.router.navigate(['/documents', document.categoryId ?? this.category(), document.id]);
  }

  /** Makes the next document from this one and opens it, to check and post. */
  protected async makeDocument(flow: DocumentFlow): Promise<void> {
    const document = this.document();
    if (flow.refused) {
      this.message.set(`${flow.name}: ${flow.refused}`);
      return;
    }
    if (!document?.id || ((this.dirty() || this.isNew()) && !(await this.save()))) {
      return;
    }
    await this.act(async () => {
      const made = await this.api.make(document.id!, flow.typeId);
      this.toasts.good(t('{0} {1} made from {2}.', flow.name, made.code ?? '', document.code));
      await this.router.navigate(['/documents', flow.categoryId ?? this.category(), made.id]);
    });
  }

  /** The document's own category, not the list's: a reversal sheet opened from the journals is filed with its journals in Reversals. */
  private async loadSheet(type: string, id: string | null, category: string, current: () => boolean = () => true): Promise<void> {
    const types = (await this.api.allowedTypes(category)).filter(t => t.idSup === type);
    if (!current()) {
      return;
    }
    this.journalTypes.set(types);
    if (!types.length && (await this.api.types().catch(error => (reportPartFailed(error), [] as ElementType[]))).some(t => t.idSup === type) && current()) {
      this.message.set(t('This sheet has row types, but none is given to you: ask an administrator for them.'));
    }
    const journals = types.length && id ? await this.api.journals(id) : [];
    if (!current()) {
      return;
    }
    this.journals.set(journals);
    this.rowCount.set(journals.length);
  }

  private setDocument(document: DocumentData): void {
    this.document.set(document);
    this.lines.set(document.transactions.map(draftOf));
    this.currencyId.set(document.transactions[0]?.currencyId ?? this.form()?.currencies.find(c => c.isBase)?.id ?? null);
    void this.loadBalances();
    void this.showRate(document.transactions[0]?.exchangeRate ?? null);
    void this.loadEInvoice(document);
  }

  /** E-invoicing of a posted document: whether it may be sent, and what the network last said of it. */
  private async loadEInvoice(document: DocumentData): Promise<void> {
    this.einvoice.set(document.posted && !document.archiveReference && document.id ? await this.api.einvoice(document.id).catch(orElse(null)) : null);
  }

  /** The network's word for the invoice, shown next to Posted: sent, approved, paid… and when the ERP booked the payment. */
  protected readonly einvoiceLabel = computed(() => {
    const state = this.einvoice();
    const sent = state?.sent;
    if (!state?.enabled && !sent) {
      return null;
    }
    const network = state?.network ?? '';
    if (!sent?.externalId) {
      return sent?.status === 'Refused' ? { kind: 'serious' as const, text: t('{0}: refused', network) } : null;
    }
    if (sent.paymentId) {
      return { kind: 'good' as const, text: t('{0}: paid, payment booked', network) };
    }
    return { kind: sent.paidOn ? 'warning' as const : 'info' as const, text: sent.paymentStatus ? t('{0}: {1}, payment {2}', network, sent.status, sent.paymentStatus) : t('{0}: {1}', network, sent.status) };
  });

  /** Send to the network (a person's press): the posted invoice goes to the network as a structured e-invoice with its PDF. */
  protected async sendEInvoice(): Promise<void> {
    const document = this.document();
    const network = this.einvoice()?.network ?? '';
    if (!document?.id) {
      return;
    }
    const yes = await this.dialogs.confirm({
      title: t('Send {0} to {1}?', document.code, network),
      message: t('The invoice goes to the client through {0} as a structured e-invoice, with its PDF. The client must be on {0}.', network),
      confirmLabel: t('Send'),
    });
    if (!yes) {
      return;
    }
    await this.act(async () => {
      const sent = await this.api.sendEInvoice(document.id!);
      this.einvoice.update(state => ({ enabled: state?.enabled ?? true, network: state?.network ?? network, sent }));
      if (sent.externalId) {
        this.toasts.good(t('{0} sent to {1}.', document.code, network));
      } else {
        this.toasts.warning(t('{0} did not take the invoice: {1}', network, sent.errors ?? sent.status));
      }
    });
  }

  /** Check with the network (a person's press): the invoice's state there; paid there books the payment against it. */
  protected async checkEInvoice(): Promise<void> {
    const document = this.document();
    const network = this.einvoice()?.network ?? '';
    if (!document?.id) {
      return;
    }
    await this.act(async () => {
      const before = this.einvoice()?.sent?.paymentId;
      const sent = await this.api.checkEInvoice(document.id!);
      this.einvoice.update(state => ({ enabled: state?.enabled ?? true, network: state?.network ?? network, sent }));
      if (sent.paymentId && !before) {
        this.toasts.good(t('Paid on {0}: the payment is booked.', network));
        await this.loadFlows(document.id!);
        void this.loadBalances();
      } else {
        this.toasts.good(t('{0} says: {1}', network, sent.paymentStatus ? `${sent.status}, ${sent.paymentStatus}` : sent.status));
      }
    });
  }

  /** A draft is held while open: if someone else holds it, it opens read only. */
  private async holdIfDraft(document: DocumentData, current: () => boolean = () => true): Promise<void> {
    if (document.posted || !document.id || this.form()?.isReversal) {
      return;
    }
    const { holder } = await this.api.holder(document.id);
    // Another document was opened meanwhile: this one is not held (its hold would outlive the screen).
    if (!current()) {
      return;
    }
    if (holder && holder !== this.session.me()?.id) {
      this.heldByOther.set(true);
      return;
    }
    await this.api.hold(document.id);
    if (!current()) {
      // Opened something else while the hold was being taken: give it back at once.
      void this.api.release(document.id).catch(() => undefined);
      return;
    }
    this.holding.set(document.id);
    // Renewed every minute while the document is open, so a hold timeout counts from when the editor was last open.
    const id = document.id;
    this.renewal = setInterval(() => void this.api.hold(id).catch(() => undefined), 60_000);
  }

  private renewal: ReturnType<typeof setInterval> | undefined;

  private release(): void {
    clearInterval(this.renewal);
    this.renewal = undefined;
    const held = this.holding();
    if (held) {
      this.holding.set(null);
      void this.api.release(held).catch(() => undefined);
    }
  }

  private async loadSides(): Promise<void> {
    const form = this.form();
    const document = this.document();
    if (!form || !document) {
      return;
    }
    const load = async (side: Side | null, id: string | null, name: string | null): Promise<SelectOption[]> => {
      if (!side) {
        return [];
      }
      const options = await sideOptions(this.api, this.entities, form.typeId, side === form.from ? 'from' : 'to', side).catch(error => (reportPartFailed(error), []));
      return id && !options.some(o => o.value === id) ? [{ value: id, label: name ?? '' }, ...options] : options;
    };
    const [from, to] = await Promise.all([load(form.from, document.fromId, document.fromName), load(form.to, document.toId, document.toName)]);
    if (this.form() !== form) {
      return;
    }
    this.sideOptions.set({ from, to });
    // A new document whose place can only be one takes it.
    const only = (side: Side | null, id: string | null | undefined, options: SelectOption[]) => side?.table === COST_CENTERS && !id && options.length === 1 ? options[0] : null;
    if (this.isNew()) {
      const [onlyFrom, onlyTo] = [only(form.from, document.fromId, from), only(form.to, document.toId, to)];
      this.document.update(d => d && ({ ...d, ...(onlyFrom && !d.fromId ? { fromId: onlyFrom.value, fromName: onlyFrom.label } : {}),
        ...(onlyTo && !d.toId ? { toId: onlyTo.value, toName: onlyTo.label } : {}) }));
      if (onlyFrom || onlyTo) {
        void this.loadBalances();
      }
    }
  }

  protected async searchSide(which: 'from' | 'to', query: string): Promise<void> {
    const form = this.form();
    const side = form?.[which];
    if (!form || !side) {
      return;
    }
    const options = await sideOptions(this.api, this.entities, form.typeId, which, side, query).catch(error => (reportPartFailed(error), []));
    this.sideOptions.update(all => ({ ...all, [which]: options }));
  }

  private async loadBalances(): Promise<void> {
    const form = this.form();
    const document = this.document();
    if (!form || !document) {
      return;
    }
    const of = async (side: Side | null, id: string | null) => {
      if (!side || !id) {
        return null;
      }
      const balances = await this.api.balance(side.table, id).catch(orElse(null));
      return balances ? balanceLcu(balances) : null;
    };
    const [from, to] = await Promise.all([of(form.from, document.fromId), of(form.to, document.toId)]);
    this.balances.set({ from, to });
  }

  /** A photo chosen on the form is stored as a file at once; the property keeps its link, saved with the rest. */
  protected async onFile(chosen: PropertyFile): Promise<void> {
    try {
      const stored = await this.files.upload(chosen.file);
      const current = this.document();
      if (current) {
        this.update({ values: { ...current.values, [chosen.property.id]: stored.link } });
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected update(change: Partial<DocumentData>): void {
    const document = this.document();
    if (document) {
      this.document.set({ ...document, ...change });
      this.dirty.set(true);
      if ('postingDate' in change || 'documentDate' in change) {
        void this.loadRate();
      }
    }
  }

  /** A saved document's rate: it counts as typed when it is not the day's, so a new date leaves it alone. */
  private async showRate(saved: number | null): Promise<void> {
    this.rateTyped = false;
    if (saved === null || !this.foreign()) {
      return this.loadRate();
    }
    this.rate.set(String(saved));
    this.noRate.set(false);
    const document = this.document();
    const day = document ? await this.api.dayRate(this.currencyId()!, dayOf(document, localToday())).catch(orElse(null)) : null;
    this.rateTyped = day !== saved;
  }

  /** The day's rate, unless someone typed one. */
  private async loadRate(): Promise<void> {
    const [currency, document] = [this.currencyId(), this.document()];
    if (!this.foreign() || !currency || !document) {
      this.rate.set('');
      this.noRate.set(false);
      this.rateTyped = false;
      return;
    }
    if (!this.rateTyped) {
      const day = await this.api.dayRate(currency, dayOf(document, localToday())).catch(orElse(null));
      this.rate.set(day === null ? '' : String(day));
      this.noRate.set(day === null);
    }
  }

  protected typeRate(value: string): void {
    this.rate.set(value);
    this.rateTyped = !!value.trim();
    this.dirty.set(true);
    if (!this.rateTyped) {
      void this.loadRate();
    }
  }

  protected pickSide(which: 'from' | 'to', id: string | null): void {
    const name = this.sideOptions()[which].find(o => o.value === id)?.label ?? null;
    this.update(which === 'from' ? { fromId: id, fromName: name } : { toId: id, toName: name });
    void this.loadBalances();
  }

  protected setLines(lines: LineDraft[]): void {
    this.lines.set(lines);
    this.dirty.set(true);
  }

  protected setCurrency(id: string | null): void {
    this.currencyId.set(id);
    this.setLines(this.lines().map(l => ({ ...l, currencyId: id })));
    this.rateTyped = false;
    void this.loadRate();
  }

  /** The ledger behind a side's balance: the work so far saved first, as on leaving for a made document. */
  protected async openLedger(which: 'from' | 'to'): Promise<void> {
    const side = this.form()?.[which];
    const id = which === 'from' ? this.document()?.fromId : this.document()?.toId;
    const link = side?.table && id ? ledgerOf(side.table, id, localToday()) : null;
    if (!link || ((this.dirty() || this.isNew()) && !(await this.save()))) {
      return;
    }
    await this.router.navigate(['/reports', link.report], { queryParams: link.params });
  }

  protected balance(value: number | null): string {
    return value === null ? '' : formatNumber(value);
  }

  protected money(value: number): string {
    return formatNumber(value);
  }

  /** Saves the document; true when it was saved. */
  protected async save(): Promise<boolean> {
    const document = this.document();
    if (!document || this.readOnly()) {
      return false;
    }
    const properties = this.propertyForm();
    if (properties && !properties.validate()) {
      this.headTab.set('properties');
      this.message.set(t('Some fields need attention.'));
      return false;
    }
    const withValues = { ...document, values: properties ? properties.toSave() : document.values };
    this.busy.set(true);
    this.message.set(null);
    try {
      let saved: DocumentData;
      if (this.isSheet()) {
        const sheet = await this.api.saveSheet(documentToSave(withValues, []), this.sheetGrid()?.toSave() ?? this.journals());
        saved = sheet.sheet;
        this.journals.set(sheet.journals);
      } else {
        const rate = Number(this.rate().replace(',', '.'));
        saved = await this.api.save(documentToSave(withValues, this.lines().map(l => ({ ...l, exchangeRate: this.foreign() && rate > 0 ? rate : null }))));
      }
      this.errors.set({});
      await this.billingPlan()?.saveIfChanged();
      this.setDocument(saved);
      this.dirty.set(false);
      this.preview.set(null);
        if (saved.id) void this.loadRecord(saved.id);
      this.toasts.good(t('{0} {1} saved.', this.form()?.name ?? 'Document', saved.code));
      if (!document.id && saved.id) {
        await this.router.navigate(['/documents', this.category(), saved.id], { replaceUrl: true });
      }
      return true;
    } catch (error) {
      const { fields, message } = errorsOf(error);
      this.errors.set(fields);
      this.message.set(message);
      return false;
    } finally {
      this.busy.set(false);
    }
  }

  /** The lines formulas work out, made again from the typed ones with the rates of the document's day. */
  protected async calculate(): Promise<void> {
    if ((this.dirty() || this.isNew()) && !(await this.save())) {
      return;
    }
    const document = this.document();
    if (!document?.id) {
      return;
    }
    await this.act(async () => {
      this.setDocument(await this.api.calculate(document.id!));
      this.errors.set({});
      this.dirty.set(false);
      this.preview.set(null);
      void this.loadRecord(document.id!);
      this.toasts.good(t('{0} calculated.', document.code));
    });
  }

  protected async post(): Promise<void> {
    if ((this.dirty() || this.isNew()) && !(await this.save())) {
      return;
    }
    const document = this.document();
    if (!document?.id) {
      return;
    }
    const yes = await this.dialogs.confirm({
      title: t('Post {0}?', document.code ?? ''),
      message: t('A posted document is final: its entries are written to the books. Mistakes are corrected by reversing it.'),
      confirmLabel: t('Post'),
    });
    if (!yes) {
      return;
    }
    await this.act(async () => {
      this.release();
      this.setDocument(await this.api.post(document.id!));
      this.preview.set(null);
      void this.loadRecord(document.id!);
      this.toasts.good(t('{0} posted.', document.code));
      const line = this.bankLineId();
      if (line) {
        await this.api.matchBankLine(line, document.id!).then(() => this.toasts.good(t('Matched to the bank statement line.')), () => this.toasts.warning(t('Not matched to the bank statement line: match it there.')));
      }
    });
  }

  protected async reverse(): Promise<void> {
    const document = this.document();
    const form = this.form();
    if (!document?.id || !form) {
      return;
    }
    // A type reversed in part shows what earlier reversals left: the quantity and the serial numbers not yet back; lines with nothing left go.
    let lines: ReverseData['lines'] = document.transactions;
    let whole = false;
    if (form.allowsPartialReversal && document.id) {
      const reversible = await this.api.reversible(document.id).catch(orElse([]));
      whole = reversible.some(l => l.whole);
      const left = new Map(reversible.map(l => [l.id, l]));
      lines = document.transactions.map(l => {
        const open = l.id ? left.get(l.id) : undefined;
        return open ? { ...l, original: l.quantity, quantity: open.left, serials: (l.serials ?? []).filter(s => open.serials.includes(s.serial)) } : l;
      }).filter(l => (l.quantity ?? 0) > 0);
    }
    const data: ReverseData = { code: document.code ?? '', lines, partial: form.allowsPartialReversal && !whole, whole };
    const result = await firstValueFrom(this.dialogs.open<ReverseResult, ReverseData, ReverseDialog>(ReverseDialog, data).closed);
    if (!result) {
      return;
    }
    await this.act(async () => {
      const reversal = await this.api.reverse(document.id!, result.postingDate, result.quantities, result.serials);
      this.toasts.good(t('{0} reversed by {1}.', document.code, reversal.code));
      await this.router.navigate(['/documents', this.category(), reversal.id]);
    });
  }

  protected async print(): Promise<void> {
    const id = this.document()?.id;
    if (!id) {
      return;
    }
    await this.act(async () => {
      const pdf = await this.api.pdf(id);
      window.open(URL.createObjectURL(pdf), '_blank', 'noopener');
    });
  }

  /** The SEPA credit transfer file of a posted payment, downloaded for the bank (the Payment run screen's right is needed). */
  protected async sepa(): Promise<void> {
    const document = this.document();
    if (!document?.id) {
      return;
    }
    await this.act(async () => {
      await downloadSepa(this.http, [document.id!], `SEPA-${document.code ?? document.id}.xml`);
    });
  }

  protected async email(): Promise<void> {
    const document = this.document();
    if (!document?.id) {
      return;
    }
    const result = await firstValueFrom(this.dialogs.open<EmailResult, string, EmailDialog>(EmailDialog, document.code ?? '').closed);
    if (result) {
      await this.act(async () => {
        await this.api.email(document.id!, result.to, result.subject, result.message);
        this.toasts.good(t('{0} sent to {1}.', document.code, result.to.join(', ')));
      });
    }
  }

  protected async repeat(): Promise<void> {
    const document = this.document();
    if (!document?.id) {
      return;
    }
    const result = await firstValueFrom(this.dialogs.open<RepeatResult, string, RepeatDialog>(RepeatDialog, document.code ?? '').closed);
    if (result) {
      await this.act(async () => {
        const copy = await this.api.repeat(document.id!, result.date, result.post);
        this.toasts.good(t('{0} repeated as {1}.', document.code, copy.code));
        await this.router.navigate(['/documents', this.category(), copy.id]);
      });
    }
  }

  protected async switchOff(): Promise<void> {
    const document = this.document();
    if (!document?.id) {
      return;
    }
    const yes = await this.dialogs.confirm({ title: t('Switch off {0}?', document.code ?? ''), message: t('The draft leaves the list. Nothing is deleted: its history stays.'),
      confirmLabel: t('Switch off'), danger: true });
    if (yes) {
      await this.act(async () => {
        this.release();
        await this.api.switchOff(document.id!);
        this.toasts.good(t('{0} switched off.', document.code));
        await this.router.navigate(['/documents', this.category()]);
      });
    }
  }

  protected go(id: string | null): void {
    if (id) {
      void this.router.navigate(['/documents', this.category(), id]);
    }
  }

  protected back(): void {
    void this.router.navigate(['/documents', this.category()]);
  }

  protected async showTab(tab: string | null): Promise<void> {
    this.tab.set(tab);
    const id = this.document()?.id;
    if (!id) {
      return;
    }
    if (tab === 'posting' && this.preview() === null) {
      await this.act(async () => {
        try {
          this.preview.set(await this.api.postingPreview(id));
        } catch (error) {
          this.preview.set([]); // the message says why; the tab stops loading
          throw error;
        }
      });
    }
    if (tab === 'history' && this.changes() === null) {
      await this.loadRecord(id);
    }
  }

  private async act(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      await work();
    } catch (error) {
      const { fields, message } = errorsOf(error);
      this.errors.set(fields);
      this.message.set(message);
    } finally {
      this.busy.set(false);
    }
  }
}
