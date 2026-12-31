import { HttpErrorResponse } from '@angular/common/http';
import { RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { WorkDetailDto, WorkSummaryDto } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { WorkDetailPageComponent } from './work-detail.page';

function summary(slug: string): WorkSummaryDto {
  return {
    id: 'work-1', slug, title: 'Свет над рекой', type: 'poem', authorId: 'author-1',
    authorName: 'Марта Верескова', authorSlug: 'martha-vereskova', annotation: 'Аннотация.',
    isbn: null, publicationYear: 2026, isCompleted: true, accessModel: 'free', isMemorial: false,
    hasPublicText: true, rightsStatus: 'confirmed', publishedAt: null, updatedAt: '2026-12-30T00:00:00Z',
    tags: [], coverUrl: null, coverAlt: null, sourceUrl: null, partCount: 1,
  };
}

function detail(slug: string, movedFromSlug: string | null = null): WorkDetailDto {
  return {
    work: summary(slug), parts: [], canonicalPath: `/works/${slug}`, movedFromSlug,
    indexable: true, description: 'Описание.', canonicalUrl: `http://localhost/works/${slug}`,
    breadcrumb: [{ name: 'Каталог', path: '/catalog' }, { name: 'Свет над рекой', path: `/works/${slug}` }],
    relatedWorks: [],
  };
}

describe('WorkDetailPageComponent', () => {
  it('sets real response status 404 and noindex for a missing work', async () => {
    const params = convertToParamMap({ slug: 'missing' });
    const responseInit = { status: 200, headers: new Headers() };
    await TestBed.configureTestingModule({
      imports: [WorkDetailPageComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: of(params), snapshot: { paramMap: params } } },
        { provide: PublicApiService, useValue: { getWork: () => throwError(() => new HttpErrorResponse({ status: 404 })) } },
        { provide: RESPONSE_INIT, useValue: responseInit },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(WorkDetailPageComponent);
    fixture.detectChanges();
    expect(responseInit.status).toBe(404);
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex, nofollow');
    expect(fixture.nativeElement.querySelector('h1')?.textContent).toBe('Произведение не найдено');
  });

  it('turns an old-slug API response into 301 with canonical Location', async () => {
    const params = convertToParamMap({ slug: 'old-demo-slug' });
    const responseInit = { status: 200, headers: new Headers() };
    await TestBed.configureTestingModule({
      imports: [WorkDetailPageComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: of(params), snapshot: { paramMap: params } } },
        { provide: PublicApiService, useValue: { getWork: () => of(detail('svet-nad-rekoy', 'old-demo-slug')) } },
        { provide: RESPONSE_INIT, useValue: responseInit },
      ],
    }).compileComponents();
    vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);

    const fixture = TestBed.createComponent(WorkDetailPageComponent);
    fixture.detectChanges();
    expect(responseInit.status).toBe(301);
    expect(responseInit.headers.get('Location')).toBe('/works/svet-nad-rekoy');
  });
});
