import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AccountDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import {
  ModerationSubmissionDetailResponse,
  StudioWorkDto,
  SubmissionQueueItemDto,
} from '../../core/studio/studio.models';
import { StudioApiService } from '../../core/studio/studio-api.service';
import { ModerationApiService } from '../../core/moderation/moderation-api.service';
import { ModerationPageComponent } from './moderation.page';

const work: StudioWorkDto = {
  id: 'work-1',
  authorId: 'author-1',
  ownerUserId: 'user-1',
  title: 'Рукопись на проверку',
  slug: 'review-draft',
  type: 'book',
  annotation: 'Аннотация',
  isbn: null,
  publicationYear: null,
  isCompleted: false,
  accessModel: 'free',
  restrictCopying: false,
  isMemorial: false,
  status: 'draft',
  moderationStatus: 'pending',
  submissionStatus: 'pendingReview',
  isSubmittedForReview: true,
  moderationRejectionReason: null,
  deletedAt: null,
  hasPublicText: false,
  rightsStatus: 'confirmed',
  publishedAt: null,
  updatedAt: '2026-12-31T10:00:00Z',
  createdAt: '2026-12-31T10:00:00Z',
  tags: [],
  coverUrl: null,
  coverAlt: null,
  sourceUrl: null,
  partCount: 1,
};

const queueItem: SubmissionQueueItemDto = { work, authorDisplayName: 'Автор Тестовый' };
const detail: ModerationSubmissionDetailResponse = {
  work,
  parts: [
    {
      part: {
        id: 'part-1',
        workId: work.id,
        title: 'Первая часть',
        slug: 'part-1',
        order: 1,
        isPreview: false,
        currentPublishedVersionId: null,
        versionCount: 1,
        deletedAt: null,
      },
      version: {
        id: 'version-1',
        versionNumber: 1,
        createdAt: '2026-12-31T10:00:00Z',
        changeSummary: '',
        isCurrentPublished: false,
        isDraft: true,
        workPartId: 'part-1',
        workId: work.id,
        blocks: [
          {
            blockId: 'block-1',
            type: 'text',
            text: 'Поданный текст <script>alert(1)</script>',
            level: null,
            mediaAssetId: null,
            imageUrl: null,
            alt: null,
            caption: null,
            source: null,
            rights: null,
            width: null,
            height: null,
            isExternal: false,
          },
        ],
      },
    },
  ],
};

describe('ModerationPageComponent', () => {
  let getModerationSubmissions: ReturnType<typeof vi.fn>;
  let getModerationSubmission: ReturnType<typeof vi.fn>;
  let approveSubmission: ReturnType<typeof vi.fn>;
  let rejectSubmission: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    getModerationSubmissions = vi.fn(() => of([queueItem]));
    getModerationSubmission = vi.fn(() => of(detail));
    approveSubmission = vi.fn(() => of({ ...work, status: 'published' as const }));
    rejectSubmission = vi.fn(() => of({ ...work, submissionStatus: 'rejected' as const }));
  });

  async function setup(roles: string[]) {
    const account = signal<AccountDto | null>({
      userId: 'moderator-1',
      email: 'moderator@example.com',
      displayName: 'Модератор',
      roles,
      emailConfirmed: true,
      twoFactorEnabled: true,
    });
    await TestBed.configureTestingModule({
      imports: [ModerationPageComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { account, sessionLoaded: signal(true) } },
        {
          provide: StudioApiService,
          useValue: {
            getModerationSubmissions,
            getModerationSubmission,
            approveSubmission,
            rejectSubmission,
          },
        },
        {
          provide: ModerationApiService,
          useValue: { listMoratoriums: () => of([]) },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(ModerationPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  function setInput(root: HTMLElement, selector: string, value: string): void {
    const field = root.querySelector<HTMLTextAreaElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input'));
  }

  it('does not call staff API for an ordinary author', async () => {
    const fixture = await setup(['User']);
    expect(getModerationSubmissions).not.toHaveBeenCalled();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Недостаточно прав');
  });

  it('loads a submission, renders text safely and approves with the real note field', async () => {
    const fixture = await setup(['Moderator']);
    const root = fixture.nativeElement as HTMLElement;
    expect(getModerationSubmissions).toHaveBeenCalledTimes(1);
    root.querySelector<HTMLButtonElement>('.submission-select')!.click();
    fixture.detectChanges();
    expect(getModerationSubmission).toHaveBeenCalledWith('work-1');
    expect(root.querySelector('.submitted-part')?.textContent).toContain(
      'Поданный текст <script>alert(1)</script>',
    );
    expect(root.querySelector('.submitted-part script')).toBeNull();

    setInput(root, '#approval-note', 'Проверено полностью');
    fixture.detectChanges();
    root.querySelector<HTMLButtonElement>('.approve-btn')!.click();
    fixture.detectChanges();
    expect(approveSubmission).toHaveBeenCalledWith('work-1', 'Проверено полностью');
    expect(rejectSubmission).not.toHaveBeenCalled();
    expect(root.querySelector('.submission-select')).toBeNull();
    expect(root.querySelector('[role="status"]')?.textContent).toContain('одобрена');
  });

  it('requires a meaningful reason and rejects through the reason DTO', async () => {
    const fixture = await setup(['Admin']);
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLButtonElement>('.submission-select')!.click();
    fixture.detectChanges();
    const rejectButton = () => root.querySelector<HTMLButtonElement>('.reject-btn')!;
    expect(rejectButton().disabled).toBe(true);
    setInput(root, '#rejection-reason', 'Уточните источник');
    fixture.detectChanges();
    expect(rejectButton().disabled).toBe(false);
    rejectButton().click();
    fixture.detectChanges();
    expect(rejectSubmission).toHaveBeenCalledWith('work-1', 'Уточните источник');
    expect(approveSubmission).not.toHaveBeenCalled();
    expect(root.querySelector('[role="status"]')?.textContent).toContain('отклонена');
  });

  it('renders an empty queue without nullable template errors', async () => {
    getModerationSubmissions.mockReturnValue(of([]));
    const fixture = await setup(['Moderator']);
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('Новых редакций на проверку нет');
    expect(root.textContent).toContain('Выберите произведение');
    expect(root.querySelector('.approve-btn')).toBeNull();
  });

  it('opens moratoriums lazily and offers no content deletion actions to a moderator', async () => {
    const fixture = await setup(['Moderator']);
    const root = fixture.nativeElement as HTMLElement;
    const tab = Array.from(root.querySelectorAll<HTMLButtonElement>('.moderation-tabs button'))
      .find((item) => item.textContent === 'Моратории')!;
    tab.click();
    fixture.detectChanges();
    expect(root.querySelector('app-moratoriums-panel')).not.toBeNull();
    expect(root.querySelector('.submission-select')).toBeNull();
    const buttons = Array.from(root.querySelectorAll('button')).map((item) => item.textContent ?? '');
    expect(buttons.some((text) => text.includes('Удалить полностью') || text === 'Убрать')).toBe(false);
  });
});
