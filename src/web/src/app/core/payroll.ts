import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { Dto } from './api';
import { language } from './i18n';

export interface PayUnit {
  id: string;
  name: string;
}

export interface PayItem {
  id: string;
  code: string | null;
  name: string;
  categoryId: string | null;
  categoryName: string | null;
  /** The units it is offered in, the default first. */
  units: PayUnit[];
}

export interface PayEmployee {
  id: string;
  code: string | null;
  name: string;
  typeName: string | null;
}

export interface PayRateInForce {
  employeeId: string;
  productId: string;
  unitId: string;
  rate: number | null;
  validFrom: string | null;
  nextRate: number | null;
  nextFrom: string | null;
}

export interface PayRateGrid {
  day: string;
  currency: string | null;
  items: PayItem[];
  employees: PayEmployee[];
  rates: PayRateInForce[];
}

export interface PayRateRow {
  id: string;
  productId: string;
  unitId: string;
  unitName: string | null;
  rate: number | null;
  validFrom: string;
}

export interface PayContract {
  employee: PayEmployee;
  currency: string | null;
  items: PayItem[];
  rates: PayRateRow[];
}

export interface PayRateInput {
  employeeId: string;
  productId: string;
  unitId: string;
  /** Null: the item is no longer paid from the day on. */
  rate: number | null;
}

/** What each employee is paid per pay item from a day on: the grid of everyone and the contract of one read the same rows. */
@Injectable({ providedIn: 'root' })
export class PayrollApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/pay-rates';

  grid(category: string, day: string): Promise<PayRateGrid> {
    return firstValueFrom(this.http.get<PayRateGrid>(`${this.base}/${encodeURIComponent(category)}`, { params: { day, language: language() } }));
  }

  contract(category: string, employee: string): Promise<PayContract> {
    return firstValueFrom(this.http.get<PayContract>(`${this.base}/${encodeURIComponent(category)}/employees/${employee}`, { params: { language: language() } }));
  }

  save(category: string, validFrom: string, rates: PayRateInput[]): Promise<{ saved: number }> {
    return firstValueFrom(this.http.post<{ saved: number }>(`${this.base}/${encodeURIComponent(category)}`, { validFrom, rates }));
  }

  remove(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base}/rows/${id}`));
  }
}

export type CalculationSetup = Dto<'CalculationSetupDto'>;
export type CalculationRate = Dto<'CalculationRateDto'>;
export type CalculationRule = Dto<'CalculationRuleDto'>;
export type CalculationBand = Dto<'CalculationBandDto'>;
export type TriedCalculation = Dto<'TriedCalculationDto'>;

/** The rates and formulas behind a document type's calculated lines; the menu item names the category of documents. */
@Injectable({ providedIn: 'root' })
export class CalculationsApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/calculations';

  setup(category: string, day: string): Promise<CalculationSetup> {
    return firstValueFrom(this.http.get<CalculationSetup>(`${this.base}/${encodeURIComponent(category)}`, { params: { day, language: language() } }));
  }

  saveRate(rate: Dto<'SaveCalculationRateRequest'>): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/rates`, rate, { params: { language: language() } }));
  }

  saveRule(category: string, rule: Dto<'SaveCalculationRuleRequest'>): Promise<unknown> {
    return firstValueFrom(this.http.post(`${this.base}/${encodeURIComponent(category)}/rules`, rule));
  }

  removeRate(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base}/rates/${id}`));
  }

  removeRule(category: string, id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`${this.base}/${encodeURIComponent(category)}/rules/${id}`));
  }

  try(category: string, trial: Dto<'TryCalculationRequest'>): Promise<TriedCalculation> {
    return firstValueFrom(this.http.post<TriedCalculation>(`${this.base}/${encodeURIComponent(category)}/try`, trial, { params: { language: language() } }));
  }
}

/** A typed pay rate: null when empty (the item stops), undefined when it is not a rate. */
export function rateOf(text: string): number | null | undefined {
  const typed = text.trim().replace(',', '.');
  return !typed ? null : /^\d+(\.\d+)?$/.test(typed) ? Number(typed) : undefined;
}

/** What filling a cell in gives: the rate typed, or a raise ("+5%", "-3%") of the one there; undefined when it can't be worked out. */
export function filled(text: string, now: number | null): number | null | undefined {
  const raise = /^([+-])\s*(\d+(?:[.,]\d+)?)\s*%$/.exec(text.trim());
  if (!raise) {
    return rateOf(text);
  }
  const share = (Number(raise[2].replace(',', '.')) / 100) * (raise[1] === '-' ? -1 : 1);
  return now === null || share < -1 ? undefined : Math.round(now * (1 + share) * 100) / 100;
}
