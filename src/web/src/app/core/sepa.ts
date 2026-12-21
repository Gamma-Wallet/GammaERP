import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

/**
 * Downloads the SEPA credit transfer file of approved or posted payments. The answer is the file itself; a refusal comes back as a blob too, so its JSON is
 * read before it is thrown, for the screen to show which payment and why.
 */
export async function downloadSepa(http: HttpClient, paymentIds: string[], name: string): Promise<void> {
  let file: Blob;
  try {
    file = await firstValueFrom(http.post('/api/v1/payment-run/sepa', paymentIds, { responseType: 'blob' }));
  } catch (error) {
    if (error instanceof HttpErrorResponse && error.error instanceof Blob) {
      const text = await error.error.text();
      let body: unknown = text;
      try {
        body = JSON.parse(text);
      } catch {
        // Not JSON: the text as it came.
      }
      throw new HttpErrorResponse({ error: body, status: error.status, statusText: error.statusText, url: error.url ?? undefined, headers: error.headers });
    }
    throw error;
  }
  const link = document.createElement('a');
  link.href = URL.createObjectURL(file);
  link.download = name;
  link.click();
  URL.revokeObjectURL(link.href);
}
