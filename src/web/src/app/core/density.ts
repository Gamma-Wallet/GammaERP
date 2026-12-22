import { Injectable, signal } from '@angular/core';

export type Density = 'comfortable' | 'compact';

const KEY = 'gamma-erp.density';

/**
 * The screens' density, a user's choice kept in the browser (the 2026-12-22 redesign): compact sets data-density on <html>, which the tokens
 * read (smaller text, rows and controls). The point of sale keeps its touch sizes.
 */
@Injectable({ providedIn: 'root' })
export class DensityService {
  readonly density = signal<Density>(read());

  constructor() {
    apply(this.density());
  }

  toggle(): void {
    this.set(this.density() === 'compact' ? 'comfortable' : 'compact');
  }

  set(density: Density): void {
    this.density.set(density);
    apply(density);
    try {
      localStorage.setItem(KEY, density);
    } catch {
      // Without storage the choice lasts until the page closes.
    }
  }
}

function read(): Density {
  try {
    return localStorage.getItem(KEY) === 'compact' ? 'compact' : 'comfortable';
  } catch {
    return 'comfortable';
  }
}

function apply(density: Density): void {
  if (typeof document !== 'undefined') {
    document.documentElement.dataset['density'] = density;
  }
}
