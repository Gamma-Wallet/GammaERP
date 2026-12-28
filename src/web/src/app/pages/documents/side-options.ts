import { DocumentApi, DocumentForm, Side } from '../../core/documents';
import { EntityApi } from '../../core/entities';
import { t } from '../../core/i18n';
import { SelectOption } from '../../ui/select';

export const COST_CENTERS = 'tbl_cost_center';

/** What a document's side offers: its cost centres as a tree (the branches chosen for the document type), else the first 50 of its register. */
export async function sideOptions(api: DocumentApi, entities: EntityApi, typeId: string, which: 'from' | 'to', side: Side, query = ''): Promise<SelectOption[]> {
  if (side.table === COST_CENTERS) {
    return (await api.places(typeId, which === 'to', query)).map(p => ({ value: p.id, label: p.name || p.code || p.id, hint: p.code ?? undefined, depth: p.depth }));
  }
  return (await entities.lookup(side.scopeId, query, 50)).items.map(o => ({ value: o.id, label: o.name || o.code || o.id, hint: o.code ?? undefined }));
}

/** What a side is called: a cost centre is a place, and a warehouse too where the lines move stock; with one on both sides, which is which. */
export function sideLabel(form: DocumentForm, which: 'from' | 'to'): string {
  const side = form[which];
  if (side?.table !== COST_CENTERS) {
    return side?.name ?? '';
  }
  const place = t(form.lineKinds.some(k => k.scopes.some(s => s.stockDirection !== 0)) ? 'Warehouse / place' : 'Place');
  return form.from?.table === form.to?.table ? `${t(which === 'from' ? 'From' : 'To')}: ${place}` : place;
}
