import { HttpErrorResponse } from '@angular/common/http';
import { RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { PartContentDto } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { WorkPartPageComponent } from './work-part.page';

const part: PartContentDto = {
  workId: 'work-1', workSlug: 'svet-nad-rekoy', workTitle: 'Свет над рекой', authorName: 'Марта Верескова',
  workVersionId: 'version-1', workPartId: 'part-1', partSlug: 'pervaya-chast', partTitle: 'Утро на воде', order: 1,
  blocks: [{ blockId: 'block-1', type: 'text', text: 'Первая строка\nУникальная средняя строка', level: null, mediaAssetId: null, imageUrl: null, alt: null, caption: null, source: null, rights: null, width: null, height: null }],
  canonicalPath: '/works/svet-nad-rekoy/part/pervaya-chast', canonicalUrl: 'http://localhost/works/svet-nad-rekoy/part/pervaya-chast',
  description: 'Открытая глава.', previousPartPath: null, nextPartPath: null, indexable: true,
};

describe('WorkPartPageComponent', () => {
  it('sets response status 404 and noindex when public text is unavailable', async () => {
    const params = convertToParamMap({ slug: 'missing', partSlug: 'chapter' });
    const responseInit = { status: 200, headers: new Headers() };
    await TestBed.configureTestingModule({
      imports: [WorkPartPageComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: of(params) } },
        { provide: PublicApiService, useValue: { getPart: () => throwError(() => new HttpErrorResponse({ status: 404 })) } },
        { provide: RESPONSE_INIT, useValue: responseInit },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(WorkPartPageComponent);
    fixture.detectChanges();
    expect(responseInit.status).toBe(404);
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex, nofollow');
    expect(fixture.nativeElement.querySelector('h1')?.textContent).toBe('Часть не найдена');
  });

  it('renders poem lines as text and keeps canonical JSON-LD out of the poem body', async () => {
    const params = convertToParamMap({ slug: 'svet-nad-rekoy', partSlug: 'pervaya-chast' });
    await TestBed.configureTestingModule({
      imports: [WorkPartPageComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: of(params) } },
        { provide: PublicApiService, useValue: { getPart: () => of(part) } },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(WorkPartPageComponent);
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.poem-line-block')?.textContent).toContain('Уникальная средняя строка');
    expect(document.head.querySelector('script[data-memorial-jsonld]')?.textContent).not.toContain('Уникальная средняя строка');
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).toBe(part.canonicalUrl);
  });
});
