import { Location } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { AccountDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { CopyrightApiService } from '../../core/moderation/copyright-api.service';
import { CasePartyViewDto, CopyrightCaseStaffDto } from '../../core/moderation/copyright.models';
import { CopyrightCasePageComponent } from './copyright-case.page';

function makeView(patch: Partial<CasePartyViewDto> = {}): CasePartyViewDto {
  return {
    caseNumber: 'CR-1', caseStatus: 'inReview', resolution: 'none', targetAction: 'temporarilyDisabled',
    version: 2, jurisdictionProfile: 'dmca', claimantEmailConfirmed: false,
    claimantPublicName: 'Заявитель Публичный', requiresEnhancedReview: false,
    createdAt: '2026-12-30T10:00:00Z', updatedAt: '2026-12-31T10:00:00Z', viewerRole: 'claimant',
    claimedWork: {
      title: 'Оригинал', author: 'Автор оригинала', firstPublicationSource: 'Первое издание',
      rightsBasis: 'Права заявителя', registrationInfo: null, licenseInfo: null,
    },
    targets: [{
      id: 'target-1', targetType: 'work', workId: 'work-1', workSlugAtFiling: 'disputed',
      workVersionId: 'version-1', workPartId: null, blockId: null, mediaAssetId: null,
      normalizedUrl: 'https://memorial.example/works/disputed', fragmentDescription: 'Глава 2',
      contentSnapshotHash: 'a'.repeat(64), action: 'temporarilyDisabled', capturedAt: '2026-12-30T10:00:00Z',
    }],
    evidence: [],
    messages: [{ id: 'message-1', side: 'claimant', authorLabel: 'Заявитель', body: 'Сообщение', createdAt: '2026-12-30T10:00:00Z' }],
    events: [{ id: 'event-1', eventType: 'caseCreated', summary: 'Заявление принято', createdAt: '2026-12-30T10:00:00Z' }],
    counterNotices: [], legalHolds: [],
    ...patch,
  };
}

function makeStaffCase(): CopyrightCaseStaffDto {
  return {
    id: 'case-id', caseNumber: 'CR-1', caseStatus: 'inReview', resolution: 'none', targetAction: 'none',
    version: 2, jurisdictionProfile: 'general', claimantPublicName: 'Заявитель', claimantEmailConfirmed: true,
    requiresEnhancedReview: false, abuseFlag: false, abuseFlagReason: null,
    lastDecisionByUserId: null, authorNotifiedAt: null, createdAt: '2026-12-30T10:00:00Z', updatedAt: '2026-12-31T10:00:00Z',
    parties: [], claimedWork: makeView().claimedWork, targets: [], evidence: [], declarations: [], counterNotices: [],
    courtActions: [], legalHolds: [], appeals: [], events: [], messages: [],
  };
}

describe('CopyrightCasePageComponent', () => {
  let getCaseView: ReturnType<typeof vi.fn>;
  let confirmCaseEmail: ReturnType<typeof vi.fn>;
  let submitCounterNotice: ReturnType<typeof vi.fn>;
  let getStaffCaseByNumber: ReturnType<typeof vi.fn>;
  let downloadEvidence: ReturnType<typeof vi.fn>;
  let replaceState: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    getCaseView = vi.fn(() => of(makeView()));
    confirmCaseEmail = vi.fn(() => of({ caseNumber: 'CR-1', emailConfirmed: true as const }));
    submitCounterNotice = vi.fn(() => of({
      id: 'cn-1', status: 'submitted', submittedAt: '2026-12-31T10:00:00Z', forwardedAt: null,
      earliestReinstatementDate: null, latestReinstatementDate: null, text: 'Возражение автора по существу',
    }));
    getStaffCaseByNumber = vi.fn(() => of(makeStaffCase()));
    downloadEvidence = vi.fn(() => of(new Blob(['proof'])));
    replaceState = vi.fn();
  });

  async function setup(options: {
    query?: Record<string, string>;
    roles?: string[];
    view?: CasePartyViewDto;
  } = {}) {
    if (options.view) getCaseView.mockReturnValue(of(options.view));
    const params = new BehaviorSubject(convertToParamMap({ publicId: 'CR-1' }));
    const query = new BehaviorSubject(convertToParamMap(options.query ?? {}));
    const account = signal<AccountDto | null>(options.roles ? {
      userId: 'user-1', email: 'user@example.org', displayName: 'Пользователь', roles: options.roles,
      emailConfirmed: true, twoFactorEnabled: false,
    } : null);
    await TestBed.configureTestingModule({
      imports: [CopyrightCasePageComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { paramMap: params.value, queryParamMap: query.value },
            paramMap: params.asObservable(), queryParamMap: query.asObservable(),
          },
        },
        { provide: Location, useValue: { replaceState } },
        { provide: AuthService, useValue: { account } },
        {
          provide: CopyrightApiService,
          useValue: {
            getCaseView,
            confirmCaseEmail,
            submitCounterNotice,
            getStaffCaseByNumber,
            downloadEvidence,
            postCaseMessage: vi.fn(() => of({})),
            submitCaseAppeal: vi.fn(() => of({ appealId: 'a-1', status: 'pending', message: 'ok' })),
            uploadEvidence: vi.fn(() => of({})),
          },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(CopyrightCasePageComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('shows token input after 401 and accepts a complete pasted private link', async () => {
    getCaseView.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 401 })));
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('#case-access-token-input')).not.toBeNull();
    expect(root.querySelector('a[href="/login?returnUrl=%2Fcopyright%2Fcase%2FCR-1"]')).not.toBeNull();
    getCaseView.mockReturnValue(of(makeView()));
    const input = root.querySelector<HTMLInputElement>('#case-access-token-input')!;
    input.value = 'https://site/copyright/case/CR-1?accessToken=TOK-SECRET-123';
    input.dispatchEvent(new Event('input', { bubbles: true }));
    fixture.detectChanges();
    root.querySelector<HTMLButtonElement>('.access-form .btn-primary')!.click();
    fixture.detectChanges();
    expect(getCaseView).toHaveBeenLastCalledWith('CR-1', 'TOK-SECRET-123');
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).not.toContain('TOK-SECRET-123');
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toContain('noindex');
  });

  it('uses query access token only in memory and cleans the URL', async () => {
    const fixture = await setup({ query: { accessToken: 'FROMEMAIL' } });
    expect(getCaseView).toHaveBeenCalledWith('CR-1', 'FROMEMAIL');
    expect(replaceState).toHaveBeenCalledWith('/copyright/case/CR-1', '');
    expect((fixture.nativeElement as HTMLElement).innerHTML).not.toContain('FROMEMAIL');
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).not.toContain('accessToken');
  });

  it('confirms email only after an explicit button click', async () => {
    const fixture = await setup({ query: { confirmToken: 'EMAILTOK' } });
    const root = fixture.nativeElement as HTMLElement;
    expect(confirmCaseEmail).not.toHaveBeenCalled();
    const button = Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find((item) => item.textContent?.includes('Подтвердить email'))!;
    button.click();
    fixture.detectChanges();
    expect(confirmCaseEmail).toHaveBeenCalledTimes(1);
    expect(confirmCaseEmail).toHaveBeenCalledWith('CR-1', 'EMAILTOK');
    expect(root.textContent).toContain('Email заявителя подтверждён');
  });

  it('renders process, resolution and target restriction as separate cards', async () => {
    const fixture = await setup();
    const cards = (fixture.nativeElement as HTMLElement).querySelectorAll('.status-card');
    expect(cards).toHaveLength(3);
    expect(cards[0].textContent).toContain('На рассмотрении специалиста');
    expect(cards[1].textContent).toContain('Решение по существу ещё не принято');
    expect(cards[2].textContent).toContain('Временно ограничен на время проверки');
  });

  it('renders messages as text and explains an unforwarded counter notice', async () => {
    const view = makeView({
      messages: [{ id: 'm-x', side: 'author', authorLabel: 'Автор', body: '<script>window.__x=1</script>', createdAt: '2026-12-31T10:00:00Z' }],
      counterNotices: [{
        id: 'cn-1', status: 'submitted', submittedAt: '2026-12-31T10:00:00Z', forwardedAt: null,
        earliestReinstatementDate: null, latestReinstatementDate: null, text: null,
      }],
    });
    const fixture = await setup({ view });
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('<script>window.__x=1</script>');
    expect(root.querySelector('.case-list script')).toBeNull();
    expect(root.textContent).toContain('Текст возражения передан специалисту на проверку');
  });

  it('requires DMCA declarations and submits a free author objection', async () => {
    const fixture = await setup({ view: makeView({ viewerRole: 'author' }) });
    const root = fixture.nativeElement as HTMLElement;
    const objection = root.querySelector<HTMLTextAreaElement>('#objection-text')!;
    objection.value = 'Свободное возражение автора по всем пунктам';
    objection.dispatchEvent(new Event('input', { bubbles: true }));
    root.querySelector<HTMLInputElement>('#include-dmca')!.click();
    fixture.detectChanges();
    root.querySelector<HTMLButtonElement>('#objection-title + .field ~ .btn-primary, section[aria-labelledby="objection-title"] > .btn-primary')!.click();
    fixture.detectChanges();
    expect(submitCounterNotice).not.toHaveBeenCalled();
    expect(root.textContent).toContain('подтвердите все декларации');
    root.querySelector<HTMLInputElement>('#include-dmca')!.click();
    fixture.detectChanges();
    root.querySelector<HTMLButtonElement>('section[aria-labelledby="objection-title"] > .btn-primary')!.click();
    fixture.detectChanges();
    expect(submitCounterNotice).toHaveBeenCalledTimes(1);
    expect(submitCounterNotice.mock.calls[0][1]).toMatchObject({ includeDmcaCounterNotice: false });
    expect(root.textContent).toContain('Возражение подано');
  });

  it('does not render the author objection for a claimant but offers appeal', async () => {
    const fixture = await setup({ view: makeView({ viewerRole: 'claimant' }) });
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('#objection-text')).toBeNull();
    expect(root.querySelector('#case-appeal-text')).not.toBeNull();
  });

  it('downloads a file through Blob URL and shows a safe 403 error', async () => {
    const view = makeView({ evidence: [{
      id: 'ev-1', fileName: 'proof.txt', contentType: 'text/plain', sizeBytes: 5,
      sha256: 'b'.repeat(64), externalUrl: null, uploadedBySide: 'claimant', createdAt: '2026-12-31T10:00:00Z',
      scanStatus: 'formatChecked', sharedWithOtherParty: false,
    }] });
    Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: vi.fn(() => 'blob:mock') });
    Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: vi.fn() });
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);
    const fixture = await setup({ view });
    const root = fixture.nativeElement as HTMLElement;
    root.querySelector<HTMLButtonElement>('.evidence-list .btn')!.click();
    expect(downloadEvidence).toHaveBeenCalledWith('ev-1', null);
    expect(URL.createObjectURL).toHaveBeenCalled();
    click.mockRestore();
    downloadEvidence.mockReturnValueOnce(throwError(() => new HttpErrorResponse({ status: 403 })));
    root.querySelector<HTMLButtonElement>('.evidence-list .btn')!.click();
    fixture.detectChanges();
    expect(root.querySelector('[role="alert"]')?.textContent).toContain('Нет права скачивать');
  });

  it('exposes legal staff panel only to LegalReviewer/Admin and not a moderator', async () => {
    const moderator = await setup({ roles: ['Moderator'] });
    expect((moderator.nativeElement as HTMLElement).textContent).not.toContain('Открыть панель специалиста');
    expect(getStaffCaseByNumber).not.toHaveBeenCalled();
    TestBed.resetTestingModule();
    const legal = await setup({ roles: ['LegalReviewer'] });
    const root = legal.nativeElement as HTMLElement;
    const open = Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find((item) => item.textContent?.includes('Открыть панель специалиста'))!;
    open.click();
    legal.detectChanges();
    expect(getStaffCaseByNumber).toHaveBeenCalledWith('CR-1');
    expect(root.textContent).toContain('Версия записи дела: 2');
  });
});
