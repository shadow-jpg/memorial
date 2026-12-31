import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AccountDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { WorkSummaryDto } from '../../core/public-api/public-api.models';
import { RecommendationApiService } from '../../core/recommendations/recommendation-api.service';
import {
  RecommendationFeedDto,
  RecommendationItemDto,
} from '../../core/recommendations/recommendation.models';
import { RecommendationShelfComponent } from './recommendation-shelf.component';

const accountDto: AccountDto = {
  userId: 'user-1',
  email: 'reader@example.test',
  displayName: 'Reader',
  roles: [],
  emailConfirmed: true,
  twoFactorEnabled: false,
};

function work(id: string, title: string): WorkSummaryDto {
  return {
    id,
    slug: `${id}-slug`,
    title,
    type: 'book',
    authorId: 'author-1',
    authorName: 'Марта Верескова',
    authorSlug: 'martha',
    annotation: 'Спокойная аннотация книги.',
    isbn: null,
    publicationYear: 2026,
    isCompleted: true,
    accessModel: 'free',
    isMemorial: false,
    hasPublicText: true,
    rightsStatus: 'confirmed',
    publishedAt: '2026-12-01T00:00:00Z',
    updatedAt: '2026-12-30T00:00:00Z',
    tags: ['тихая проза'],
    coverUrl: null,
    coverAlt: null,
    sourceUrl: null,
    partCount: 1,
  };
}

function recommendation(id: string, title: string, reason: string): RecommendationItemDto {
  return { work: work(id, title), reason, reasonCode: 'sharedTag', matchedTags: ['тихая проза'] };
}

function feed(items: RecommendationItemDto[] = [
  recommendation('w1', 'Первая книга', 'Общая тема: тихая проза'),
  recommendation('w2', 'Вторая книга', 'Вы читали этого автора'),
]): RecommendationFeedDto {
  return { items, isPersonalized: true, coldStartReason: null };
}

describe('RecommendationShelfComponent', () => {
  let fixture: ComponentFixture<RecommendationShelfComponent> | null;
  let account: ReturnType<typeof signal<AccountDto | null>>;
  let getForYou: ReturnType<typeof vi.fn>;
  let getForWork: ReturnType<typeof vi.fn>;
  let setFeedback: ReturnType<typeof vi.fn>;
  let getNotInterested: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    fixture = null;
    account = signal<AccountDto | null>(accountDto);
    getForYou = vi.fn(() => of(feed()));
    getForWork = vi.fn(() => of(feed()));
    setFeedback = vi.fn((workId: string, feedback: 'notInterested' | null) =>
      of({ workId, feedback, updatedAt: '2026-12-31T12:00:00Z' }),
    );
    getNotInterested = vi.fn(() => of({ items: [] }));
    await TestBed.configureTestingModule({
      imports: [RecommendationShelfComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { account } },
        {
          provide: RecommendationApiService,
          useValue: { getForYou, getForWork, setFeedback, getNotInterested },
        },
      ],
    }).compileComponents();
  });

  afterEach(() => {
    fixture?.destroy();
    fixture = null;
  });

  function create(): ComponentFixture<RecommendationShelfComponent> {
    fixture = TestBed.createComponent(RecommendationShelfComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('renders work links, metadata and a visible reason for every card', () => {
    const current = create();
    const cards = current.nativeElement.querySelectorAll('.rec-card');
    expect(cards).toHaveLength(2);
    expect(cards[0].textContent).toContain('Первая книга');
    expect(cards[0].textContent).toContain('Общая тема: тихая проза');
    expect(cards[1].textContent).toContain('Вы читали этого автора');
    expect(cards[0].querySelector('h3 a')?.getAttribute('href')).toBe('/works/w1-slug');
    expect(cards[0].textContent).toContain('Книга');
  });

  it('loads work-specific recommendations when requested', () => {
    fixture = TestBed.createComponent(RecommendationShelfComponent);
    fixture.componentInstance.source = 'work';
    fixture.componentInstance.workId = 'work-1';
    fixture.detectChanges();
    expect(getForWork).toHaveBeenCalledWith('work-1', 6);
    expect(getForYou).not.toHaveBeenCalled();
  });

  it('hides a card optimistically and restores it with undo', () => {
    const current = create();
    const firstButton = current.nativeElement.querySelector('.not-interested-btn') as HTMLButtonElement;
    firstButton.click();
    current.detectChanges();
    expect(setFeedback).toHaveBeenCalledWith('w1', 'notInterested');
    expect(current.nativeElement.querySelectorAll('.rec-card')).toHaveLength(1);
    expect(current.nativeElement.querySelector('.rec-grid').textContent).not.toContain('Первая книга');
    const undo = current.nativeElement.querySelector('.recommendation-undo button') as HTMLButtonElement;
    expect(undo.textContent).toContain('Вернуть в рекомендации');
    undo.click();
    current.detectChanges();
    expect(setFeedback).toHaveBeenCalledWith('w1', null);
    expect(current.nativeElement.querySelectorAll('.rec-card')).toHaveLength(2);
    expect(current.nativeElement.querySelector('.rec-grid').textContent).toContain('Первая книга');
  });

  it('rolls back an optimistic dismissal and announces an API error', () => {
    setFeedback.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    const current = create();
    (current.nativeElement.querySelector('.not-interested-btn') as HTMLButtonElement).click();
    current.detectChanges();
    expect(current.nativeElement.querySelectorAll('.rec-card')).toHaveLength(2);
    expect(current.nativeElement.querySelector('[role="alert"]').textContent).toContain(
      'Не удалось сохранить отметку',
    );
    expect(current.nativeElement.querySelector('.recommendation-undo')).toBeNull();
  });

  it('shows cold-start explanations to a guest without feedback controls', () => {
    account.set(null);
    getForYou.mockReturnValue(
      of({ items: feed().items, isPersonalized: false, coldStartReason: 'Подборка редакции для новых читателей' }),
    );
    const current = create();
    expect(current.nativeElement.textContent).toContain('Подборка редакции для новых читателей');
    expect(current.nativeElement.querySelectorAll('.rec-card')).toHaveLength(2);
    expect(current.nativeElement.querySelector('.not-interested-btn')).toBeNull();
    expect(current.nativeElement.querySelector('.hidden-feedback-block')).toBeNull();
    expect(setFeedback).not.toHaveBeenCalled();
  });

  it('shows an empty state with a real catalog link', () => {
    getForYou.mockReturnValue(of({ items: [], isPersonalized: false, coldStartReason: null }));
    const current = create();
    expect(current.nativeElement.textContent).toContain('Пока рекомендаций нет');
    expect(current.nativeElement.querySelector('a[href="/catalog"]')).not.toBeNull();
  });

  it('loads hidden feedback and handles an unavailable work without inventing its title', () => {
    getNotInterested.mockReturnValue(
      of({
        items: [
          { workId: 'hidden-1', createdAt: '2026-12-31', work: null },
          { workId: 'w2', createdAt: '2026-12-30', work: work('w2', 'Вторая книга') },
        ],
      }),
    );
    const current = create();
    const show = [...current.nativeElement.querySelectorAll('button')].find((button) =>
      button.textContent?.includes('Показать скрытые из рекомендаций'),
    ) as HTMLButtonElement;
    show.click();
    current.detectChanges();
    expect(getNotInterested).toHaveBeenCalledOnce();
    expect(current.nativeElement.textContent).toContain('Материал сейчас скрыт или удалён');
    const unavailable = [...current.nativeElement.querySelectorAll('.hidden-feedback-list li')].find(
      (entry) => entry.textContent?.includes('Материал сейчас скрыт или удалён'),
    ) as HTMLElement;
    (unavailable.querySelector('button') as HTMLButtonElement).click();
    current.detectChanges();
    expect(setFeedback).toHaveBeenCalledWith('hidden-1', null);
    expect(current.nativeElement.querySelector('.hidden-feedback-list').textContent).not.toContain(
      'Материал сейчас скрыт или удалён',
    );
    expect(current.nativeElement.textContent).toContain('Отметка снята');
  });

  it('keeps a load failure contained and offers a retry', () => {
    getForYou.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    const current = create();
    expect(current.nativeElement.querySelector('[role="alert"]').textContent).toContain(
      'Не удалось загрузить рекомендации',
    );
    expect(current.nativeElement.querySelector('button')?.textContent).toContain('Повторить');
  });
});
