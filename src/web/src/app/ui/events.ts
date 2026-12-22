// Typed reads of a DOM event in templates (audit item 25), in place of $any($event.target).

type ValueElement = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement;

/** The text of the input, select or text area the event came from. */
export function textOf(event: Event): string {
  return (event.target as ValueElement).value;
}

/** Whether the checkbox the event came from is ticked. */
export function checkedOf(event: Event): boolean {
  return (event.target as HTMLInputElement).checked;
}

/** The input element the event came from (a file input, say). */
export function inputOf(event: Event): HTMLInputElement {
  return event.target as HTMLInputElement;
}

/** The select element the event came from. */
export function selectOf(event: Event): HTMLSelectElement {
  return event.target as HTMLSelectElement;
}
