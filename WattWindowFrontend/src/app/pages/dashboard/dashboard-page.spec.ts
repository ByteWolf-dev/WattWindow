import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { PriceSlotDto } from '../../models/api.models';
import { DashboardPage } from './dashboard-page';

const slot = (id: number, hourUtc: number, eurPerKWh: number): PriceSlotDto => ({
  id,
  market: 'AT',
  startUtc: new Date(Date.UTC(2026, 11, 6, 23 + hourUtc)).toISOString(),
  endUtc: new Date(Date.UTC(2026, 11, 6, 24 + hourUtc)).toISOString(),
  priceEurPerMWh: eurPerKWh * 1000,
  priceEurPerKWh: eurPerKWh,
  fetchedAtUtc: '2026-12-06T13:00:00Z',
});
const today = Array.from({ length: 24 }, (_, h) => slot(h + 1, h, 0.2 + h / 100));

describe('DashboardPage', () => {
  let http: HttpTestingController;

  beforeAll(() => {
    // jsdom has neither; Chart.js only needs them to exist.
    window.matchMedia ??= (() => ({ matches: false, addEventListener() {}, removeEventListener() {} })) as never;
    HTMLCanvasElement.prototype.getContext = (() => null) as never;
  });

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
    vi.spyOn(console, 'error').mockImplementation(() => undefined); // "Failed to create chart" without a real canvas
  });

  const render = async () => {
    const fixture = TestBed.createComponent(DashboardPage);
    fixture.detectChanges();
    TestBed.tick();
    return fixture;
  };
  const req = (path: string): TestRequest => http.expectOne((r) => r.url === `/api/prices/${path}`);
  const settle = async (fixture: Awaited<ReturnType<typeof render>>) => {
    await new Promise((r) => setTimeout(r));
    TestBed.tick();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };
  const text = (el: HTMLElement, sel: string) => [...el.querySelectorAll(sel)].map((e) => e.textContent!.replace(/\s+/g, ' ').trim());

  it('shows loading states until the prices arrive', async () => {
    const fixture = await render();
    const el = fixture.nativeElement as HTMLElement;
    expect(text(el, '[aria-busy=true]')).toEqual(['…', 'Loading prices…', 'Loading prices…', 'Loading price history…']);
    req('current').flush(null, { status: 404, statusText: 'Not Found' });
    for (const path of ['today', 'tomorrow', 'range']) req(path).flush([]);
  });

  it('shows the current price, today, an unpublished tomorrow and the history', async () => {
    const fixture = await render();
    req('current').flush(today[23]);
    req('today').flush(today);
    req('tomorrow').flush([]);
    req('range').flush(today);
    const el = await settle(fixture);

    const tiles = text(el, '.tile');
    expect(tiles[0]).toContain('43.00 ct/kWh');
    expect(tiles[0]).toContain('23:00–00:00'); // 22:00 UTC on the Vienna clock
    expect(tiles[0]).toContain("One of today's most expensive hours");
    expect(tiles[1]).toContain('31.50 ct/kWh');
    expect(tiles[2]).toContain('20.00 ct/kWh');
    expect(tiles[3]).toContain('43.00 ct/kWh');
    expect(text(el, '.state')).toEqual(["Tomorrow's prices are published around 14:00. This page checks again every few minutes."]);
    expect(el.querySelectorAll('canvas').length).toBe(2);
    expect(text(el, 'app-price-day:first-of-type tbody tr').length).toBe(24);
  });

  it('tells "no price for this hour" apart from a broken server, and retries on request', async () => {
    const fixture = await render();
    req('current').flush('No current price available.', { status: 404, statusText: 'Not Found' });
    req('today').flush(null, { status: 500, statusText: 'Server Error' });
    req('tomorrow').flush([]);
    req('range').flush({ title: 'Service Unavailable' }, { status: 503, statusText: 'Unavailable' });
    let el = await settle(fixture);

    expect(text(el, '.tile')).toEqual(['Right now–No price stored for this hour yet.']);
    expect(text(el, '.state').join(' ')).toContain('Prices are unavailable right now.');
    expect(text(el, '.state').join(' ')).toContain('The price history is unavailable right now.');
    expect(el.querySelectorAll('.state button').length).toBe(2); // Try again, for today and the history

    el.querySelector<HTMLButtonElement>('app-price-day .state button')!.click();
    TestBed.tick();
    req('today').flush(today);
    el = await settle(fixture);
    expect(text(el, '.tile').length).toBe(4);
  });

  it('loads 30 days of history when asked', async () => {
    const fixture = await render();
    req('current').flush(null, { status: 404, statusText: 'Not Found' });
    req('today').flush([]);
    req('tomorrow').flush([]);
    const first = req('range');
    const span = (r: TestRequest) => Date.parse(r.request.params.get('end')!) - Date.parse(r.request.params.get('start')!);
    expect(span(first) / 86_400_000).toBeCloseTo(7);
    first.flush([]);
    const el = await settle(fixture);

    [...el.querySelectorAll<HTMLButtonElement>('.range button')].find((b) => b.textContent!.includes('30'))!.click();
    TestBed.tick();
    const second = req('range');
    expect(span(second) / 86_400_000).toBeCloseTo(30);
    second.flush([]);
    expect(text(await settle(fixture), '.history .state')).toEqual(['No prices stored for the last 30 days.']);
  });
});
