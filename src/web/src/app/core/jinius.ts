import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** A company row the screen maps to a Jinius code. */
export interface JiniusItem {
  id: string;
  name: string;
  code: string | null;
  rate: number | null;
  group: string | null;
}

/** A Jinius code, and the VAT rate or unit it is proposed for when nothing is set yet. */
export interface JiniusCode {
  code: string;
  rate: number | null;
  unit: string | null;
}

export interface JiniusProperty {
  code: string;
  name: string;
}

export interface JiniusChoices {
  environments: { name: string; apiBase: string | null }[];
  vatCodes: JiniusCode[];
  unitCodes: JiniusCode[];
  vatGroups: JiniusItem[];
  units: JiniusItem[];
  documentTypes: JiniusItem[];
  paymentTypes: JiniusItem[];
  costCenters: JiniusItem[];
  companyProperties: JiniusProperty[];
  partnerProperties: JiniusProperty[];
}

/** Which property holds each of the three tax numbers. */
export interface JiniusNumbers {
  vat?: string | null;
  tin?: string | null;
  registration?: string | null;
}

/** The codes JSON the engine reads; what the page does not show (how a received invoice is entered) is kept as it is. */
export interface JiniusCodes {
  vat: Partial<Record<string, string>>;
  unit: Partial<Record<string, string>>;
  defaultUnit: string | null;
  company: JiniusNumbers;
  partner: JiniusNumbers;
  dueDays: number;
  documentTypes: string[];
  payment: { documentTypeId?: string | null; bankId?: string | null };
}

export interface JiniusSettings {
  id: string;
  environment: string;
  apiBase: string;
  clientId: string;
  secretSet: boolean;
  codes: Partial<JiniusCodes> | null;
}

export interface JiniusSetup {
  available: boolean;
  country: string | null;
  unavailable: string | null;
  settings: JiniusSettings | null;
  choices: JiniusChoices | null;
}

export interface JiniusInput {
  environment: string;
  apiBase: string;
  clientId: string;
  clientSecret: string | null;
  codes: JiniusCodes;
}

export interface JiniusTest {
  tokenOk: boolean;
  companyFound: boolean | null;
  problem: string | null;
}

/** The codes as saved; for a first setup, proposed: VAT groups by their rate, units by their code, tax numbers by their property. The person checks and saves them. */
export function jiniusCodesOf(saved: Partial<JiniusCodes> | null | undefined, choices: JiniusChoices | null): JiniusCodes {
  if (saved) {
    return {
      ...saved, vat: { ...saved.vat }, unit: { ...saved.unit }, defaultUnit: saved.defaultUnit ?? null, company: { ...saved.company }, partner: { ...saved.partner },
      dueDays: saved.dueDays ?? 30, documentTypes: [...(saved.documentTypes ?? [])], payment: { ...saved.payment },
    };
  }
  const vat: Partial<Record<string, string>> = {};
  for (const g of choices?.vatGroups ?? []) {
    const code = choices?.vatCodes.find(c => c.rate !== null && c.rate === g.rate);
    if (code) { vat[g.id] = code.code; }
  }
  const unit: Partial<Record<string, string>> = {};
  for (const u of choices?.units ?? []) {
    const code = choices?.unitCodes.find(c => c.unit !== null && c.unit === u.code);
    if (code) { unit[u.id] = code.code; }
  }
  const numbers = (properties: JiniusProperty[] | undefined): JiniusNumbers => {
    const held = (code: string): string | null => properties?.some(p => p.code === code) ? code : null;
    return { vat: held('TAX_NUMBER'), tin: held('TAX_NUMBER'), registration: held('REG_NUMBER') };
  };
  return { vat, unit, defaultUnit: choices?.unitCodes.at(0)?.code ?? null, company: numbers(choices?.companyProperties), partner: numbers(choices?.partnerProperties),
    dueDays: 30, documentTypes: [], payment: {} };
}

/** Currencies and payments › Jinius (Cyprus): the connection to the e-invoicing network and its codes. */
@Injectable({ providedIn: 'root' })
export class JiniusApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/einvoicing';

  get(language: string): Promise<JiniusSetup> {
    return firstValueFrom(this.http.get<JiniusSetup>(`${this.base}/setup`, { params: { language } }));
  }

  save(input: JiniusInput): Promise<JiniusSettings> {
    return firstValueFrom(this.http.put<JiniusSettings>(`${this.base}/provider`, input));
  }

  test(): Promise<JiniusTest> {
    return firstValueFrom(this.http.post<JiniusTest>(`${this.base}/provider/test`, null));
  }

  switchOff(): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base}/provider`));
  }
}
