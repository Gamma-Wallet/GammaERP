import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { FiscalReceipt } from './pos';

/** A company row the screen maps to an easyPos code. */
export interface FiskalizimiItem {
  id: string;
  name: string;
  code: string | null;
  rate: number | null;
  isCash: boolean;
  fiscalise: boolean;
  isReversal: boolean;
  /** The folder a document type sits in. */
  group?: string | null;
}

export interface FiskalizimiCode {
  code: string;
  label: string;
}

export interface FiskalizimiChoices {
  environments: { name: string; apiBase: string }[];
  vatCodes: FiskalizimiCode[];
  paymentTypes: string[];
  unitCodes: FiskalizimiCode[];
  vatGroups: FiskalizimiItem[];
  paymentMethods: FiskalizimiItem[];
  units: FiskalizimiItem[];
  documentTypes: FiskalizimiItem[];
  costCenters: FiskalizimiItem[];
  partnerTypes: FiskalizimiItem[];
  partnerCategories: FiskalizimiItem[];
}

/** The bank account an easyPos ACCOUNT payment names on the bill. */
export interface FiskalizimiBank {
  iban?: string | null;
  holder?: string | null;
  bankName?: string | null;
  swift?: string | null;
  country?: string | null;
  countryCode?: string | null;
  currency?: string | null;
}

/** The codes JSON the engine reads (every mapping is a row of configuration, not code). */
export interface FiskalizimiCodes {
  vat: Partial<Record<string, string>>;
  payment: Partial<Record<string, string>>;
  unit: Partial<Record<string, string>>;
  defaultUnit?: string | null;
  unpaidPayment?: string | null;
  operator?: string | null;
  bank?: FiskalizimiBank;
  cash?: { deposit: string[]; withdraw: string[] };
  purchase?: { documentTypeId?: string | null; creditNoteTypeId?: string | null; costCenterId?: string | null; supplierTypeId?: string | null; supplierCategoryId?: string | null };
}

export interface FiskalizimiSettings {
  id: string;
  environment: string;
  apiBase: string;
  tokenSet: boolean;
  tokenFingerprint: string | null;
  tokenReadable: boolean;
  integrationApp: string | null;
  nipt: string;
  checkedOn: string | null;
  autoOpeningCash: boolean;
  eInvoicing: boolean;
  codes: Partial<FiskalizimiCodes> | null;
}

export interface Fiskalizimi {
  available: boolean;
  country: string | null;
  unavailable: string | null;
  settings: FiskalizimiSettings | null;
  choices: FiskalizimiChoices | null;
}

export interface FiskalizimiInput {
  environment: string;
  token: string | null;
  integrationApp: string | null;
  codes: FiskalizimiCodes;
  autoOpeningCash: boolean;
  eInvoicing: boolean;
  fiscaliseTypeIds: string[];
}

export interface FiskalizimiOperator {
  name: string;
  code: string;
}

/** A posted document that should have gone to the tax system and has no receipt (the server stopped between posting and sending). */
export interface NotSentDocument {
  id: string;
  categoryId: string | null;
  code: string | null;
  postingDate: string | null;
  party: string | null;
  total: number;
}

export interface NotSentPage {
  rows: NotSentDocument[];
  total: number;
  page: number;
  pageSize: number;
}

export interface FiskalizimiRegisterPage {
  rows: FiscalReceipt[];
  total: number;
  page: number;
  pageSize: number;
}

export interface SupplierInvoiceRow {
  fic: string;
  number: string | null;
  issuedOn: string | null;
  supplierNipt: string | null;
  supplierName: string | null;
  total: number;
  vat: number;
  typeOfInvoice: string | null;
  isEinvoice: boolean;
  eic: string | null;
  isCorrective: boolean;
  importedDocumentId: string | null;
  importedCode: string | null;
}

export interface SupplierInvoiceLine {
  index: number;
  code: string | null;
  name: string;
  unit: string | null;
  quantity: number;
  unitPriceNet: number;
  vatRate: number;
  totalNet: number;
  totalGross: number;
  productId: string | null;
  productName: string | null;
  vatGroupId: string | null;
}

export interface SupplierInvoiceDetail {
  invoice: SupplierInvoiceRow;
  supplierId: string | null;
  supplierFound: string | null;
  lines: SupplierInvoiceLine[];
  ready: boolean;
}

/** Codes as saved, with every part present (empty maps for a first setup). */
export function codesOf(saved: Partial<FiskalizimiCodes> | null | undefined): FiskalizimiCodes {
  return {
    vat: { ...(saved?.vat ?? {}) }, payment: { ...(saved?.payment ?? {}) }, unit: { ...(saved?.unit ?? {}) },
    defaultUnit: saved?.defaultUnit ?? null, unpaidPayment: saved?.unpaidPayment ?? null, operator: saved?.operator ?? null,
    bank: { ...(saved?.bank ?? {}) },
    cash: { deposit: [...(saved?.cash?.deposit ?? [])], withdraw: [...(saved?.cash?.withdraw ?? [])] },
    purchase: { ...(saved?.purchase ?? {}) },
  };
}

/** Settings › Fiskalizimi (Albania): the easyPos connection, its codes, the fiscal register and the supplier invoices the tax system holds. */
@Injectable({ providedIn: 'root' })
export class FiskalizimiApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/fiskalizimi';

  get(language: string): Promise<Fiskalizimi> {
    return firstValueFrom(this.http.get<Fiskalizimi>(this.base, { params: { language } }));
  }

  save(input: FiskalizimiInput): Promise<Fiskalizimi> {
    return firstValueFrom(this.http.put<Fiskalizimi>(this.base, input));
  }

  switchOff(): Promise<unknown> {
    return firstValueFrom(this.http.delete(this.base));
  }

  operators(): Promise<FiskalizimiOperator[]> {
    return firstValueFrom(this.http.get<FiskalizimiOperator[]>(`${this.base}/operators`));
  }

  register(filter: { from?: string | null; to?: string | null; status?: string | null; operation?: string | null; page: number }): Promise<FiskalizimiRegisterPage> {
    const params: Record<string, string> = { page: String(filter.page) };
    for (const key of ['from', 'to', 'status', 'operation'] as const) {
      const value = filter[key];
      if (value) {
        params[key] = value;
      }
    }
    return firstValueFrom(this.http.get<FiskalizimiRegisterPage>(`${this.base}/register`, { params }));
  }

  notSent(page = 1): Promise<NotSentPage> {
    return firstValueFrom(this.http.get<NotSentPage>(`${this.base}/not-sent`, { params: { page: String(page) } }));
  }

  /** Sends a posted document that has no receipt yet, as its posting would have. */
  sendNotSent(documentId: string): Promise<FiscalReceipt> {
    return firstValueFrom(this.http.post<FiscalReceipt>(`${this.base}/documents/${documentId}/send`, {}));
  }

  sendAgain(id: string): Promise<FiscalReceipt> {
    return firstValueFrom(this.http.post<FiscalReceipt>(`${this.base}/receipts/${id}/send-again`, {}));
  }

  /** easyPos's own printout of a fiscalised bill: A4 PDF, a receipt PNG (58/80/110 mm) or the e-invoice PDF. */
  pdf(id: string, type: 'A4' | 'receipt' | 'eInvoice', width: number | null, language: string): Promise<Blob> {
    const params: Record<string, string> = { type, language };
    if (width) {
      params['width'] = String(width);
    }
    return firstValueFrom(this.http.get(`${this.base}/receipts/${id}/pdf`, { params, responseType: 'blob' }));
  }

  supplierInvoices(from: string, to: string, page: number): Promise<{ rows: SupplierInvoiceRow[]; page: number; more: boolean }> {
    return firstValueFrom(this.http.get<{ rows: SupplierInvoiceRow[]; page: number; more: boolean }>(`${this.base}/supplier-invoices`,
      { params: { from, to, page: String(page) } }));
  }

  supplierInvoice(fic: string, language: string): Promise<SupplierInvoiceDetail> {
    return firstValueFrom(this.http.get<SupplierInvoiceDetail>(`${this.base}/supplier-invoices/${encodeURIComponent(fic)}`, { params: { language } }));
  }

  /** Makes a draft purchase document of the invoice (never posted): the pairings chosen for lines not paired yet. */
  createDraft(fic: string, lines: { index: number; productId: string }[]): Promise<{ id: string; code: string | null }> {
    return firstValueFrom(this.http.post<{ id: string; code: string | null }>(`${this.base}/supplier-invoices/${encodeURIComponent(fic)}/draft`, { lines }));
  }

  products(term: string, language: string): Promise<FiskalizimiItem[]> {
    return firstValueFrom(this.http.get<FiskalizimiItem[]>(`${this.base}/products`, { params: { term, language } }));
  }
}
