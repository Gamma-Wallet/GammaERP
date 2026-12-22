import { HttpErrorResponse } from '@angular/common/http';
import { WritableSignal } from '@angular/core';
import { sharedToasts } from '../ui/toast';
import { errorsOf } from './entities';
import { t } from './i18n';

/*
 * The screens' one error policy (audit item 24).
 *
 * - What the person asked for (a page's load, a button's action): the API's refusal shows inline, in the page's message line, through
 *   attempt() or by setting the message with errorsOf(). Toasts are for what was done ("Invoice 42 posted."), not for refusals.
 * - A part of a screen that can do without its data (choices, a side panel, a badge): `.catch(orElse(fallback))` gives the fallback (a call started without waiting: `.catch(reportPartFailed)`). It stays quiet only
 *   when the API says the data is not open to this user (403) or does not exist (404); any other failure still gives the fallback but
 *   shows a warning toast, so a broken call never looks like an empty list.
 */

/** Whether an error only means "not open to you" or "not there": an optional part then just stays empty. */
export function expectedAbsence(error: unknown): boolean {
  return error instanceof HttpErrorResponse && (error.status === 403 || error.status === 404);
}

/** Tells the person that part of the screen could not load (a warning toast), unless the data is simply not open to them. */
export function reportPartFailed(error: unknown): void {
  if (!expectedAbsence(error)) {
    sharedToasts()?.warning(t('Part of this screen could not be loaded: {0}', errorsOf(error).message));
  }
}

/** For .catch(): gives the fallback when the call fails; a failure other than 403 / 404 is reported (see the policy above). */
export function orElse<F>(fallback: F): (error: unknown) => F {
  return error => {
    reportPartFailed(error);
    return fallback;
  };
}

/**
 * Runs what the person asked for: busy while it runs, the message line cleared first and set to the API's refusal if it fails.
 * Gives back the work's answer, or undefined when it failed.
 */
export async function attempt<T>(busy: WritableSignal<boolean> | null, message: WritableSignal<string | null>, work: () => Promise<T>): Promise<T | undefined> {
  busy?.set(true);
  message.set(null);
  try {
    return await work();
  } catch (error) {
    message.set(errorsOf(error).message);
    return undefined;
  } finally {
    busy?.set(false);
  }
}
