import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { MemorialResponse, WorkSummaryDto } from '../../core/public-api/public-api.models';
import { PublicApiService } from '../../core/public-api/public-api.service';
import { AuthService } from '../../core/auth/auth.service';
import { MemoryBookApiService } from '../../features/memorial/memory-book-api.service';
import { MemorialPageComponent } from './memorial.page';

const bibliographicWork: WorkSummaryDto = {
  id: 'work-1', slug: 'svistunov-kharakter-1979', title: 'Характер', type: 'collection',
  authorId: 'poet', authorName: 'Валерий Егорович Свистунов', authorSlug: 'valeriy-svistunov',
  annotation: 'Библиографическая запись.', isbn: null, publicationYear: 1979, isCompleted: true,
  accessModel: 'metadataOnly', isMemorial: true, hasPublicText: false, rightsStatus: 'pending',
  publishedAt: null, updatedAt: '2026-12-30T00:00:00Z', tags: [], coverUrl: null, coverAlt: null,
  sourceUrl: null, partCount: 0,
};

const response: MemorialResponse = {
  poetName: 'Валерий Егорович Свистунов', bornOn: '1947-01-17', birthPlace: 'Донецк',
  lifeDatesNote: 'Дата рождения подтверждена; остальные даты уточняются.',
  biography: ['Проверенный биографический абзац.'],
  chronology: [{
    id: 'event-1', dateLabel: '1966', sortYear: 1966, title: 'Переезд в Волжский',
    description: 'Событие по источнику.', sourceUrl: 'https://example.org/source',
    sourceTitle: 'Биографическая справка', verificationStatus: 'verifiedBySource',
  }],
  bibliography: [bibliographicWork],
  media: [{
    id: 'audio-1', kind: 'audio', title: 'Чтение стихотворения', url: 'https://example.org/audio.mp3',
    alt: '', caption: 'Архивная запись', sourceUrl: 'https://example.org/source', rights: 'Права подтверждены',
    transcript: 'Первая строка\n[неразборчиво]\nПоследняя строка', transcriptVerified: false,
    durationSeconds: 90, updatedAt: '2026-12-30T00:00:00Z',
  }],
  sources: [{ title: 'Архивная справка', url: 'https://example.org/source', note: 'Источник биографии.' }],
  rightsNote: 'Материалы публикуются после проверки прав.',
};

describe('MemorialPageComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [MemorialPageComponent],
      providers: [
        provideRouter([]),
        { provide: PublicApiService, useValue: { getMemorial: () => of(response) } },
        {
          provide: MemoryBookApiService,
          useValue: {
            getApproved: () => of({ items: [] }),
            submit: () => of({ status: 'pending', message: 'ok' }),
          },
        },
        {
          provide: AuthService,
          useValue: { account: signal(null), sessionLoaded: signal(true) },
        },
      ],
    }).compileComponents();
  });

  it('renders sourced chronology without invented life dates', () => {
    const fixture = TestBed.createComponent(MemorialPageComponent);
    fixture.detectChanges();
    const element: HTMLElement = fixture.nativeElement;
    const text = element.textContent ?? '';

    expect(element.querySelector('h1')?.textContent).toBe('Валерий Егорович Свистунов');
    expect(text).toContain('Переезд в Волжский');
    expect(text).toContain('Подтверждено источником');
    expect(text).toContain('Архивная справка');
    expect(text).not.toContain('живёт и сейчас');
    expect(text).not.toMatch(/1947\s*[–—-]\s*\d{4}/);
    expect(element.querySelector('a[href="/works/svistunov-kharakter-1979"]')).not.toBeNull();
  });

  it('provides audio without autoplay, a visible transcript and an accessible catalog link', () => {
    const fixture = TestBed.createComponent(MemorialPageComponent);
    fixture.detectChanges();
    const element: HTMLElement = fixture.nativeElement;
    const audio = element.querySelector('audio');
    const transcript = element.querySelector('details.transcript');
    const allBooks = element.querySelector('a.memorial-books-fab');

    expect(audio).not.toBeNull();
    expect(audio?.hasAttribute('autoplay')).toBe(false);
    expect(audio?.getAttribute('preload')).toBe('metadata');
    expect(transcript?.hasAttribute('open')).toBe(true);
    expect(transcript?.textContent).toContain('[неразборчиво]');
    expect(transcript?.textContent).toContain('Транскрипт требует проверки человеком');
    expect(allBooks?.getAttribute('aria-label')).toBe('Все книги');
    expect(allBooks?.getAttribute('title')).toBe('Все книги');
    expect(allBooks?.getAttribute('href')).toBe('/catalog');
    expect(allBooks?.querySelector('img')?.getAttribute('alt')).toBe('');
  });
});
