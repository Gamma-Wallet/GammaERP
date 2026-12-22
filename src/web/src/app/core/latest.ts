/**
 * The newest of overlapping loads wins. A screen that reloads when its filter, page or record changes can start a second load before the first
 * answers; if the first answers last, its older answer would cover the newer one. Each load takes a ticket when it starts and, after every wait,
 * goes on only while it is still the newest; an older answer is dropped.
 *
 *   private readonly loads = new Latest();
 *   private async load(query: Query): Promise<void> {
 *     const current = this.loads.start();
 *     const page = await this.api.list(query);
 *     if (!current()) return;
 *     this.rows.set(page.items);
 *   }
 */
export class Latest {
  private newest = 0;

  /** Starts a load: the function given back says whether it is still the newest. */
  start(): () => boolean {
    const mine = ++this.newest;
    return () => mine === this.newest;
  }
}
