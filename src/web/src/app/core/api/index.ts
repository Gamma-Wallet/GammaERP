// Types generated from the API's OpenAPI document (audit item 23): `npm run api:types` after a backend change; CI fails when they drift.
import type { components } from './schema';

/** A response or request body exactly as the API describes it, by its C# record name. */
export type Dto<K extends keyof components['schemas']> = components['schemas'][K];
