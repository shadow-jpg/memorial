import { ParamMap, ActivatedRoute, NavigationEnd, Router, convertToParamMap, provideRouter } from '@angular/router';
import { TestBed } from '@angular/core/testing';
import { BehaviorSubject, Subject, of } from 'rxjs';
import { CatalogQuery, PagedResult, WorkSummaryDto } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { CatalogPageComponent } from './catalog.page';

const work: WorkSummaryDto = {
  id: 'work-1', slug: 'svet-nad-rekoy', title: 'Свет над рекой', type: 'poem',
  authorId: 'author-1', authorName: 'Марта Верескова', authorSlug: 'martha-vereskova',
  annotation: 'Открытое стихотворение.', isbn: null, publicationYear: 2026, isCompleted: true,
  accessModel: 'free', isMemorial: false, hasPublicText: true, rightsStatus: 'confirmed',
  publishedAt: '2026-12-01T00:00:00Z', updatedAt: '2026-12-30T00:00:00Z', tags: ['река'],
  coverUrl: null, coverAlt: null, sourceUrl: null, partCount: 1,
};

function page(pageNumber: number): PagedResult<WorkSummaryDto> {
  return { items: [work], total: 36, page: pageNumber, pageSize: 12 };
}

describe('CatalogPageComponent', () => {
  let queryParams: BehaviorSubject<ParamMap>;
  let navigationEnds: Subject<NavigationEnd>;
  let navigationId = 0;
  let getCatalog: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    queryParams = new BehaviorSubject<ParamMap>(convertToParamMap({}));
    navigationEnds = new Subject<NavigationEnd>();
    getCatalog = vi.fn((query: CatalogQuery) => of(page(query.page ?? 1)));
    await TestBed.configureTestingModule({
      imports: [CatalogPageComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            queryParamMap: queryParams.asObservable(),
            get snapshot() {
              return { queryParamMap: queryParams.value };
            },
          },
        },
        { provide: PublicApiService, useValue: { getCatalog } },
      ],
    }).compileComponents();
    Object.defineProperty(TestBed.inject(Router), 'events', {
      configurable: true,
      value: navigationEnds.asObservable(),
    });
  });

  function emitNavigation(): void {
    navigationId += 1;
    navigationEnds.next(new NavigationEnd(navigationId, '/catalog', `/catalog?navigation=${navigationId}`));
  }

  it('uses index,follow on a clean catalog and noindex,nofollow on search', async () => {
    const fixture = TestBed.createComponent(CatalogPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('index, follow');

    queryParams.next(convertToParamMap({ q: 'река' }));
    emitNavigation();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex, nofollow');
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).not.toContain('?q=');
  });

  it('omits completed for all works and preserves explicit true and false selections', async () => {
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(CatalogPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const element: HTMLElement = fixture.nativeElement;
    const select = element.querySelector<HTMLSelectElement>('select[name="completed"]')!;
    const form = element.querySelector<HTMLFormElement>('form')!;

    select.value = '';
    form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    expect(navigate.mock.calls.at(-1)?.[1]?.queryParams).not.toHaveProperty('completed');

    select.value = 'true';
    form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    expect(navigate.mock.calls.at(-1)?.[1]?.queryParams).toMatchObject({ completed: 'true' });

    select.value = 'false';
    form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    expect(navigate.mock.calls.at(-1)?.[1]?.queryParams).toMatchObject({ completed: 'false' });
  });

  it('renders real pagination links and reloads when query params change', async () => {
    const fixture = TestBed.createComponent(CatalogPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const element: HTMLElement = fixture.nativeElement;
    const secondPage = element.querySelector<HTMLAnchorElement>('a[aria-label="Страница 2"]');
    expect(secondPage?.getAttribute('href')).toBe('/catalog?page=2');

    queryParams.next(convertToParamMap({ page: '2', q: 'река' }));
    emitNavigation();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(getCatalog).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2, q: 'река' }));
    expect(fixture.nativeElement.querySelector('input[name="q"]').value).toBe('река');
  });
});
