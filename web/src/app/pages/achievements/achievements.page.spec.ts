import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PLATFORM_ID, signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AccountDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { GamificationApiService } from '../../core/gamification/gamification-api.service';
import {
  AchievementDto,
  GamificationMeDto,
} from '../../core/gamification/gamification.models';
import { AchievementsPageComponent } from './achievements.page';

const accountDto: AccountDto = {
  userId: 'user-1',
  email: 'reader@example.test',
  displayName: 'Reader',
  roles: [],
  emailConfirmed: true,
  twoFactorEnabled: false,
};

function achievement(
  code: string,
  name: string,
  category: string,
  overrides: Partial<AchievementDto> = {},
): AchievementDto {
  return {
    code,
    name,
    description: 'Спокойное и содержательное чтение без гонки.',
    category,
    milestone: 1,
    progress: 0,
    unitLabel: 'книг',
    earned: false,
    earnedAt: null,
    ruleVersion: 1,
    ...overrides,
  };
}

function me(): GamificationMeDto {
  return {
    settings: { achievementsEnabled: true, showPublic: false },
    totals: {
      activeHours: 12.5,
      completedWorks: 7,
      distinctPurchasedWorks: 2,
      distinctSupportedAuthors: 2,
      readAuthors: 5,
    },
    achievements: [
      achievement('first-hour', 'Первый тихий час', 'activeHours', {
        milestone: 1,
        progress: 1,
        unitLabel: 'ч',
        earned: true,
        earnedAt: '2026-12-31T10:00:00Z',
      }),
      achievement('timeless', 'Вневременная библиотека', 'activeHours', {
        milestone: 5000,
        progress: 10,
        unitLabel: 'ч',
      }),
      achievement('first-book', 'Первый переплёт', 'completedBooks'),
      achievement('support', 'Жест поддержки', 'supportAuthors'),
      achievement('poetry', 'Точка ритма', 'poetry'),
      achievement('explore', 'Новая тропа', 'exploration'),
      achievement('memory', 'Пять страниц жизни', 'memorial'),
    ],
    readingMap: [
      { label: 'Книги', count: 4 },
      { label: 'Стихотворения', count: 3 },
    ],
  };
}

describe('AchievementsPageComponent', () => {
  let fixture: ComponentFixture<AchievementsPageComponent> | null;
  let account: ReturnType<typeof signal<AccountDto | null>>;
  let currentMe: GamificationMeDto;
  let getMyGamification: ReturnType<typeof vi.fn>;
  let updateSettings: ReturnType<typeof vi.fn>;
  let platformId: string;

  beforeEach(async () => {
    fixture = null;
    platformId = 'browser';
    account = signal<AccountDto | null>(accountDto);
    currentMe = me();
    getMyGamification = vi.fn(() => of(currentMe));
    updateSettings = vi.fn(() => of({ achievementsEnabled: true, showPublic: true }));
    await TestBed.configureTestingModule({
      imports: [AchievementsPageComponent],
      providers: [
        provideRouter([]),
        { provide: PLATFORM_ID, useFactory: () => platformId },
        {
          provide: AuthService,
          useValue: { account, sessionLoaded: signal(true), loadSession: vi.fn() },
        },
        {
          provide: GamificationApiService,
          useValue: {
            getMyGamification,
            updateSettings,
            getPublicAchievements: vi.fn(),
          },
        },
      ],
    }).compileComponents();
  });

  afterEach(() => {
    fixture?.destroy();
    fixture = null;
  });

  async function create(): Promise<ComponentFixture<AchievementsPageComponent>> {
    fixture = TestBed.createComponent(AchievementsPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('does not request personal gamification during server rendering', async () => {
    platformId = 'server';
    const current = await create();
    expect(getMyGamification).not.toHaveBeenCalled();
    expect(current.nativeElement.textContent).toContain('без рейтингов, стриков');
    expect(current.nativeElement.textContent).not.toContain('Личная сводка');
    expect(current.nativeElement.querySelector('.ach-card')).toBeNull();
  });

  it('does not request personal data for a guest and shows principles and login', async () => {
    account.set(null);
    const current = await create();
    expect(getMyGamification).not.toHaveBeenCalled();
    expect(current.nativeElement.textContent).toContain('Личные достижения открываются после входа');
    expect(current.nativeElement.textContent).toContain('без рейтингов, стриков');
    expect(current.nativeElement.querySelector('a[href^="/login"]')).not.toBeNull();
  });

  it('renders all six categories, an earned badge and clamped native progress', async () => {
    const current = await create();
    const headings = [...current.nativeElement.querySelectorAll('.ach-category > h2')].map(
      (heading) => heading.textContent,
    );
    expect(headings).toEqual([
      'Активное время чтения',
      'Завершённые книги и произведения',
      'Поддержка авторов',
      'Поэзия и сборники',
      'Исследование каталога',
      'Страницы мемориального архива',
    ]);
    expect(current.nativeElement.textContent).toContain('Первый тихий час');
    expect(current.nativeElement.textContent).toContain('Получено');
    const progress = current.nativeElement.querySelector('progress.ach-progress') as HTMLProgressElement;
    expect(progress.value).toBe(10);
    expect(progress.max).toBe(5000);
    expect(progress.value).toBeLessThanOrEqual(progress.max);
    expect(current.nativeElement.textContent).toContain('10 из 5');
    expect(current.nativeElement.textContent).toContain('ч');
  });

  it('keeps public sharing off by default and achievement display enabled', async () => {
    const current = await create();
    const publicToggle = current.nativeElement.querySelector('#ach-public-toggle') as HTMLInputElement;
    const enabledToggle = current.nativeElement.querySelector('#ach-enabled-toggle') as HTMLInputElement;
    expect(publicToggle.checked).toBe(false);
    expect(enabledToggle.checked).toBe(true);
    expect(current.nativeElement.textContent).toContain('По умолчанию выключено');
  });

  it('renders the reading map as accessible text rows without charts or currency', async () => {
    const current = await create();
    const table = current.nativeElement.querySelector('.reading-map-table') as HTMLTableElement;
    expect(table.textContent).toContain('Книги');
    expect(table.textContent).toContain('4');
    expect(table.textContent).toContain('Стихотворения');
    expect(table.textContent).toContain('3');
    expect(current.nativeElement.querySelector('canvas')).toBeNull();
    expect(current.nativeElement.textContent).not.toContain('₽');
    expect(current.nativeElement.textContent).not.toContain('$');
    expect(current.nativeElement.textContent).toContain('Завершено произведений');
    expect(current.nativeElement.textContent).toContain('7');
  });

  it('updates only showPublic when its checkbox changes', async () => {
    const current = await create();
    const toggle = current.nativeElement.querySelector('#ach-public-toggle') as HTMLInputElement;
    toggle.click();
    current.detectChanges();
    expect(updateSettings).toHaveBeenCalledWith({ showPublic: true });
    expect(updateSettings.mock.calls[0][0]).not.toHaveProperty('achievementsEnabled');
    expect(toggle.checked).toBe(true);
  });

  it('rolls back the checkbox and announces an update failure', async () => {
    updateSettings.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    const current = await create();
    const toggle = current.nativeElement.querySelector('#ach-public-toggle') as HTMLInputElement;
    toggle.click();
    current.detectChanges();
    expect(toggle.checked).toBe(false);
    expect(current.nativeElement.querySelector('[role="alert"]').textContent).toContain(
      'Не удалось сохранить настройку',
    );
  });

  it('keeps settings available but hides cards when achievements are disabled', async () => {
    currentMe = {
      ...me(),
      settings: { achievementsEnabled: false, showPublic: false },
      achievements: [],
    };
    const current = await create();
    expect(current.nativeElement.textContent).toContain('Достижения отключены в ваших настройках');
    expect(current.nativeElement.querySelectorAll('.ach-card')).toHaveLength(0);
    const enabled = current.nativeElement.querySelector('#ach-enabled-toggle') as HTMLInputElement;
    expect(enabled.checked).toBe(false);
    expect(enabled.disabled).toBe(false);
  });

  it('shows a helpful message instead of an empty reading-map table', async () => {
    currentMe = { ...me(), readingMap: [] };
    const current = await create();
    expect(current.nativeElement.textContent).toContain(
      'Карта чтения появится, когда вы завершите первые произведения',
    );
    expect(current.nativeElement.querySelector('.reading-map-table')).toBeNull();
  });

  it('offers a fresh login after the personal API returns 401', async () => {
    getMyGamification.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 401 })));
    const current = await create();
    expect(current.nativeElement.querySelector('[role="alert"]').textContent).toContain(
      'Сессия завершена — войдите снова',
    );
    expect(current.nativeElement.querySelector('[role="alert"] a[href^="/login"]')).not.toBeNull();
  });
});
