import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { HomeResponse, WorkSummaryDto } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { RecommendationApiService } from '../../core/recommendations/recommendation-api.service';
import { HomePageComponent } from './home.page';

const work: WorkSummaryDto = {
  id: 'recommendation-1',
  slug: 'tihaya-kniga',
  title: 'Тихая книга',
  type: 'book',
  authorId: 'author-1',
  authorName: 'Марта Верескова',
  authorSlug: 'martha',
  annotation: 'Аннотация.',
  isbn: null,
  publicationYear: 2026,
  isCompleted: true,
  accessModel: 'free',
  isMemorial: false,
  hasPublicText: true,
  rightsStatus: 'confirmed',
  publishedAt: '2026-12-01T00:00:00Z',
  updatedAt: '2026-12-30T00:00:00Z',
  tags: [],
  coverUrl: null,
  coverAlt: null,
  sourceUrl: null,
  partCount: 1,
};

const home: HomeResponse = {
  featuredWorks: [],
  latestWorks: [],
  memorialTeaser: {
    title: 'Мемориальный архив',
    description: 'Отдельный архивный контур.',
    href: '/memorial',
  },
};

describe('HomePageComponent recommendations', () => {
  it('renders the recommendation shelf and its real reason in the platform section', async () => {
    await TestBed.configureTestingModule({
      imports: [HomePageComponent],
      providers: [
        provideRouter([]),
        { provide: PublicApiService, useValue: { getHome: () => of(home) } },
        { provide: AuthService, useValue: { account: signal(null) } },
        {
          provide: RecommendationApiService,
          useValue: {
            getForYou: () =>
              of({
                items: [
                  {
                    work,
                    reason: 'Уникальная причина на главной',
                    reasonCode: 'editorial',
                    matchedTags: [],
                  },
                ],
                isPersonalized: false,
                coldStartReason: 'Редакционный cold start',
              }),
            getForWork: () => of({ items: [], isPersonalized: false, coldStartReason: null }),
            setFeedback: vi.fn(),
            getNotInterested: () => of({ items: [] }),
          },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(HomePageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('app-recommendation-shelf')).not.toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Уникальная причина на главной');
    expect(
      fixture.nativeElement.querySelector('app-recommendation-shelf + .memorial-teaser'),
    ).not.toBeNull();
    fixture.destroy();
  });
});
