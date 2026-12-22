import { inject } from '@angular/core';
import { CanDeactivateFn } from '@angular/router';
import { Dialogs } from '../ui/dialog';
import { t } from './i18n';

/** A screen that can hold changes not saved yet (the document editor). */
export interface HoldsChanges {
  hasUnsavedChanges(): boolean;
}

/** Leaving a screen with unsaved changes asks first; closing or reloading the tab is guarded by the screen's own beforeunload. */
export const unsavedGuard: CanDeactivateFn<HoldsChanges> = async component => {
  if (!component?.hasUnsavedChanges?.()) {
    return true;
  }
  return inject(Dialogs).confirm({
    title: t('Leave without saving?'),
    message: t('The changes on this page are not saved. They are lost if you leave.'),
    confirmLabel: t('Leave'),
    danger: true,
  });
};
