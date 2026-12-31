import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AccountDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { DeletionPreviewDto, StudioWorkDto } from '../../core/studio/studio.models';
import { StudioApiService } from '../../core/studio/studio-api.service';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { AuthorMoratoriumDto } from '../../core/moderation/moderation.models';
import { StudioPageComponent } from './studio.page';

function makeWork(patch: Partial<StudioWorkDto> = {}): StudioWorkDto {
  return {
    id: 'work-1',
    authorId: 'author-1',
    ownerUserId: 'user-1',
    title: 'Зимняя книга',
    slug: 'winter',
    type: 'book',
    annotation: '',
    isbn: null,
    publicationYear: null,
    isCompleted: false,
    accessModel: 'free',
    restrictCopying: false,
    isMemorial: false,
    status: 'draft',
    moderationStatus: 'pending',
    submissionStatus: 'none',
    isSubmittedForReview: false,
    moderationRejectionReason: null,
    deletedAt: null,
    hasPublicText: false,
    rightsStatus: 'pending',
    publishedAt: null,
    updatedAt: '2026-12-31T10:00:00Z',
    createdAt: '2026-12-31T10:00:00Z',
    tags: [],
    coverUrl: null,
    coverAlt: null,
    sourceUrl: null,
    partCount: 2,
    ...patch,
  };
}

const preview: DeletionPreviewDto = {
  mode: 'soft',
  targetKind: 'work',
  targetId: 'work-1',
  objectTitle: 'Зимняя книга',
  impact: { chapters: 2, versions: 4, images: 1, comments: 0, libraryEntries: 0 },
  requiresExactTitle: false,
  requiresReauthentication: false,
  confirmationToken: null,
  expiresAt: null,
  warnings: [],
};

describe('StudioPageComponent', () => {
  let getWorks: ReturnType<typeof vi.fn>;
  let restoreWork: ReturnType<typeof vi.fn>;
  let deletionPreview: ReturnType<typeof vi.fn>;
  let submitMoratoriumAppeal: ReturnType<typeof vi.fn>;

  const activeMoratorium: AuthorMoratoriumDto = {
    id: 'mor-1', targetType: 'work', targetId: 'work-1', workId: 'work-1', workVersionId: null,
    reasonCode: 'rights-claim', reasonText: 'Проверка прав по жалобе', createdAt: '2026-12-30T10:00:00Z',
    startsAt: '2026-12-30T10:00:00Z', endsAt: null, isIndefinite: true, liftedAt: null,
    liftReason: null, status: 'active',
  };

  beforeEach(() => {
    submitMoratoriumAppeal = vi.fn(() => of({ appealId: 'appeal-1', status: 'pending', message: 'ok' }));
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', {
      configurable: true,
      value() {
        this.open = true;
      },
    });
    Object.defineProperty(HTMLDialogElement.prototype, 'close', {
      configurable: true,
      value() {
        this.open = false;
        this.dispatchEvent(new Event('close'));
      },
    });
  });

  async function setup(roles: string[], work = makeWork(), moratoriums: AuthorMoratoriumDto[] = []) {
    const account = signal<AccountDto | null>({
      userId: 'user-1',
      email: 'a@example.com',
      displayName: 'Автор',
      roles,
      emailConfirmed: true,
      twoFactorEnabled: false,
    });
    getWorks = vi.fn(() => of([work]));
    restoreWork = vi.fn(() => of({ ...work, deletedAt: null }));
    deletionPreview = vi.fn(() => of(preview));
    await TestBed.configureTestingModule({
      imports: [StudioPageComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { account, sessionLoaded: signal(true) } },
        {
          provide: StudioApiService,
          useValue: {
            getWorks,
            restoreWork,
            deletionPreview,
            softDeleteWork: vi.fn(),
            hardDeleteWork: vi.fn(),
          },
        },
        {
          provide: ModerationApiService,
          useValue: {
            getMyMoratoriums: () => of(moratoriums),
            submitMoratoriumAppeal,
          },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(StudioPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('hides both deletion actions from a moderator without admin', async () => {
    const fixture = await setup(['Moderator']);
    const card = (fixture.nativeElement as HTMLElement).querySelector('.work-card')!;
    expect(card.querySelector('.soft-delete-btn')).toBeNull();
    expect(card.querySelector('.hard-delete-btn')).toBeNull();
    expect(card.querySelector('.restore-work-btn')).toBeNull();
  });

  it('opens soft and hard flows from separate author buttons', async () => {
    const fixture = await setup(['User']);
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLButtonElement>('.soft-delete-btn')!.click();
    fixture.detectChanges();
    expect(deletionPreview).toHaveBeenLastCalledWith('work', 'work-1', 'soft');
    expect(root.querySelector<HTMLDialogElement>('.soft-dialog')!.open).toBe(true);
    expect(root.querySelector<HTMLDialogElement>('.hard-step1-dialog')!.open).toBe(false);
    root.querySelector<HTMLButtonElement>('.soft-dialog .btn')!.click();
    root.querySelector<HTMLButtonElement>('.hard-delete-btn')!.click();
    fixture.detectChanges();
    expect(deletionPreview).toHaveBeenLastCalledWith('work', 'work-1', 'hard');
    expect(root.querySelector<HTMLDialogElement>('.hard-step1-dialog')!.open).toBe(true);
  });

  it('renders rejection markup as text rather than executable HTML', async () => {
    const fixture = await setup(
      ['User'],
      makeWork({
        submissionStatus: 'rejected',
        moderationRejectionReason: '<img src=x onerror=alert(1)>',
      }),
    );
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('.rejection-reason')?.textContent).toContain(
      '<img src=x onerror=alert(1)>',
    );
    expect(root.querySelector('img[src="x"]')).toBeNull();
  });

  it('restores a hidden work and replaces its status without reload', async () => {
    const fixture = await setup(['User'], makeWork({ deletedAt: '2026-12-30T10:00:00Z' }));
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLButtonElement>('.restore-work-btn')!.click();
    fixture.detectChanges();
    expect(restoreWork).toHaveBeenCalledWith('work-1');
    expect(root.querySelector('.work-status')?.textContent).not.toContain('Убрана');
    expect(root.querySelector('[role="status"]')?.textContent).toContain(
      'Произведение восстановлено',
    );
  });

  it('shows an indefinite author moratorium and blocks deletion without offering lift', async () => {
    const fixture = await setup(['User'], makeWork(), [activeMoratorium]);
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('Под мораторием');
    expect(root.textContent).toContain('Проверка прав по жалобе');
    expect(root.textContent).toContain('Пока не сниму');
    expect(root.textContent).toContain('Обжаловать мораторий');
    expect(root.textContent).not.toContain('Снять мораторий');
    expect(root.querySelector('.soft-delete-btn')).toBeNull();
    expect(root.querySelector('.hard-delete-btn')).toBeNull();
  });

  it('requires ten characters and submits an author moratorium appeal', async () => {
    const fixture = await setup(['User'], makeWork(), [activeMoratorium]);
    const root = fixture.nativeElement as HTMLElement;
    const open = Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find((item) => item.textContent === 'Обжаловать мораторий')!;
    open.click();
    fixture.detectChanges();
    const form = root.querySelector<HTMLFormElement>('.appeal-form')!;
    form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    expect(submitMoratoriumAppeal).not.toHaveBeenCalled();
    const text = root.querySelector<HTMLTextAreaElement>('#author-appeal-text')!;
    text.value = 'Прошу пересмотреть ограничение';
    text.dispatchEvent(new Event('input', { bubbles: true }));
    form.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    fixture.detectChanges();
    expect(submitMoratoriumAppeal).toHaveBeenCalledWith('mor-1', 'Прошу пересмотреть ограничение');
    expect(root.textContent).toContain('Апелляция отправлена');
  });
});
