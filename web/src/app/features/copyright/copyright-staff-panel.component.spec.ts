import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { CopyrightApiService } from '../../core/moderation/copyright-api.service';
import { CopyrightCaseStaffDto } from '../../core/moderation/copyright.models';
import { CopyrightStaffPanelComponent } from './copyright-staff-panel.component';

function makeCase(patch: Partial<CopyrightCaseStaffDto> = {}): CopyrightCaseStaffDto {
  return {
    id: 'case-id', caseNumber: 'CR-1', caseStatus: 'inReview', resolution: 'none',
    targetAction: 'temporarilyDisabled', version: 2, jurisdictionProfile: 'dmca',
    claimantPublicName: 'Заявитель', claimantEmailConfirmed: true, requiresEnhancedReview: false,
    abuseFlag: false, abuseFlagReason: null, lastDecisionByUserId: 'reviewer-a', authorNotifiedAt: null,
    createdAt: '2026-12-30T10:00:00Z', updatedAt: '2026-12-31T10:00:00Z', parties: [],
    claimedWork: { title: 'Оригинал', author: null, firstPublicationSource: 'Источник', rightsBasis: 'Права', registrationInfo: null, licenseInfo: null },
    targets: [{
      id: 'target-1', targetType: 'work', workId: 'work-1', workSlugAtFiling: 'book', workVersionId: 'v-1',
      workPartId: null, blockId: null, mediaAssetId: null, normalizedUrl: 'https://site/works/book',
      fragmentDescription: null, contentSnapshotHash: 'a'.repeat(64), action: 'temporarilyDisabled',
      linkedMoratoriumId: null, capturedAt: '2026-12-30T10:00:00Z',
    }],
    evidence: [{
      id: 'ev-1', fileName: 'proof.txt', contentType: 'text/plain', sizeBytes: 4, sha256: 'b'.repeat(64),
      externalUrl: null, uploadedBySide: 'claimant', createdAt: '2026-12-30T10:00:00Z',
      scanStatus: 'formatChecked', sharedWithOtherParty: false,
    }],
    declarations: [], counterNotices: [], courtActions: [], legalHolds: [],
    appeals: [{
      id: 'appeal-1', caseId: 'case-id', caseNumber: 'CR-1', appealSide: 'author', text: 'Прошу пересмотреть',
      status: 'pending', createdAt: '2026-12-31T10:00:00Z', originalReviewerId: 'reviewer-a',
      reviewedByUserId: null, reviewedAt: null, resolutionNote: null,
    }],
    events: [], messages: [],
    ...patch,
  };
}

describe('CopyrightStaffPanelComponent', () => {
  let getStaffCaseByNumber: ReturnType<typeof vi.fn>;
  let getStaffCaseContacts: ReturnType<typeof vi.fn>;
  let staffRestriction: ReturnType<typeof vi.fn>;
  let staffWorkflow: ReturnType<typeof vi.fn>;
  let staffResolveCaseAppeal: ReturnType<typeof vi.fn>;
  let staffShareEvidence: ReturnType<typeof vi.fn>;
  let staffGetTargetSnapshot: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    getStaffCaseByNumber = vi.fn(() => of(makeCase()));
    getStaffCaseContacts = vi.fn(() => of({
      claimant: { email: 'private@example.org', phone: null, address: null },
      authorEmails: [{ userId: 'author-1', email: 'author@example.org', displayName: 'Автор' }],
    }));
    staffRestriction = vi.fn(() => of(makeCase({ version: 3 })));
    staffWorkflow = vi.fn(() => of(makeCase({ version: 3 })));
    staffResolveCaseAppeal = vi.fn(() => of(makeCase({ version: 3, resolution: 'reinstated' })));
    staffShareEvidence = vi.fn(() => of({}));
    staffGetTargetSnapshot = vi.fn(() => of({ contentSnapshot: '{"text":"<script>alert(1)</script>"}' }));
  });

  async function setup() {
    await TestBed.configureTestingModule({
      imports: [CopyrightStaffPanelComponent],
      providers: [{
        provide: CopyrightApiService,
        useValue: {
          getStaffCaseByNumber,
          getStaffCaseContacts,
          staffRestriction,
          staffWorkflow,
          staffResolveCaseAppeal,
          staffShareEvidence,
          staffGetTargetSnapshot,
          staffGetRepeatAssessment: vi.fn(),
          staffPostCaseMessage: vi.fn(),
          staffReviewCounterNotice: vi.fn(),
          staffAddCourtAction: vi.fn(),
          staffClearCourtAction: vi.fn(),
          staffConfirmInfringement: vi.fn(),
          staffFlagClaimantAbuse: vi.fn(),
        },
      }],
    }).compileComponents();
    const fixture = TestBed.createComponent(CopyrightStaffPanelComponent);
    fixture.componentInstance.caseNumber = 'CR-1';
    fixture.detectChanges();
    return fixture;
  }

  function button(root: HTMLElement, text: string): HTMLButtonElement {
    return Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find((item) => item.textContent?.includes(text))!;
  }

  function fill(root: HTMLElement, selector: string, value: string): void {
    const input = root.querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    input.value = value;
    input.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function submit(root: HTMLElement): void {
    root.querySelector<HTMLFormElement>('.action-form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  }

  it('loads the case version and reveals decrypted contacts only on request', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('Версия записи дела: 2');
    expect(root.textContent).not.toContain('private@example.org');
    button(root, 'Показать приватные контакты').click();
    fixture.detectChanges();
    expect(getStaffCaseContacts).toHaveBeenCalledWith('case-id');
    expect(root.textContent).toContain('private@example.org');
  });

  it('uses 48 hours by default and null duration for indefinite moratorium', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Обычный мораторий').click();
    fixture.detectChanges();
    expect(root.querySelector<HTMLSelectElement>('.staff-duration-select')!.value).toBe('48');
    fill(root, '#staff-action-reason', 'Основание ограничения');
    submit(root);
    fixture.detectChanges();
    expect(staffRestriction.mock.calls[0][1]).toMatchObject({
      expectedVersion: 2, mode: 'temporaryMoratorium', durationHours: 48, isIndefinite: false,
    });
    expect(root.textContent).toContain('Версия записи дела: 3');

    button(root, 'Обычный мораторий').click();
    fixture.detectChanges();
    const select = root.querySelector<HTMLSelectElement>('.staff-duration-select')!;
    select.value = 'indefinite';
    select.dispatchEvent(new Event('change', { bubbles: true }));
    fill(root, '#staff-action-reason', 'До отдельного снятия');
    submit(root);
    expect(staffRestriction.mock.calls[1][1]).toMatchObject({ durationHours: null, isIndefinite: true });
  });

  it('keeps the same operation key after a network failure', async () => {
    staffRestriction
      .mockImplementationOnce(() => throwError(() => new HttpErrorResponse({ status: 0 })))
      .mockImplementationOnce(() => of(makeCase({ version: 3 })));
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Обычный мораторий').click();
    fixture.detectChanges();
    fill(root, '#staff-action-reason', 'Основание ограничения');
    submit(root);
    fixture.detectChanges();
    submit(root);
    fixture.detectChanges();
    expect(staffRestriction).toHaveBeenCalledTimes(2);
    expect(staffRestriction.mock.calls[0][2]).toBe(staffRestriction.mock.calls[1][2]);
    expect(staffRestriction.mock.calls[0][2]).toBeTruthy();
  });

  it('requires territory for LegalHold and sends ISO review date when provided', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Правовое удержание LegalHold').click();
    fixture.detectChanges();
    fill(root, '#staff-action-reason', 'Судебное основание удержания');
    submit(root);
    fixture.detectChanges();
    expect(staffRestriction).not.toHaveBeenCalled();
    expect(root.textContent).toContain('Территория действия LegalHold обязательна');
    fill(root, '#staff-territory', 'RU');
    fill(root, '#staff-review-by', '2027-01-15');
    submit(root);
    expect(staffRestriction.mock.calls[0][1]).toMatchObject({
      mode: 'legalHold', territory: 'RU', legalBasis: 'Судебное основание удержания', reviewBy: '2027-01-15T00:00:00Z',
    });
  });

  it('reloads a fresh case and preserves the explanation on version conflict', async () => {
    staffWorkflow.mockReturnValue(throwError(() => new HttpErrorResponse({
      status: 409, error: { code: 'version_conflict', detail: 'Conflict' },
    })));
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Взять в рассмотрение').click();
    fixture.detectChanges();
    expect(getStaffCaseByNumber).toHaveBeenCalledTimes(2);
    expect(root.textContent).toContain('конфликт версий');
  });

  it('explains different reviewer requirement and updates case after accepted appeal', async () => {
    staffResolveCaseAppeal.mockReturnValueOnce(throwError(() => new HttpErrorResponse({
      status: 409, error: { code: 'different_reviewer_required' },
    })));
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Рассмотреть: удовлетворить').click();
    fixture.detectChanges();
    fill(root, '#staff-action-note', 'Нужно восстановить доступ');
    submit(root);
    fixture.detectChanges();
    expect(root.textContent).toContain('должен рассматривать другой специалист');
    staffResolveCaseAppeal.mockReturnValueOnce(of(makeCase({ version: 4, resolution: 'reinstated' })));
    submit(root);
    fixture.detectChanges();
    expect(fixture.componentInstance['staffCase']()?.resolution).toBe('reinstated');
  });

  it('shares evidence, reloads it and renders snapshot markup as text', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    button(root, 'Передать доступ другой стороне').click();
    fixture.detectChanges();
    expect(staffShareEvidence).toHaveBeenCalledWith('ev-1');
    expect(getStaffCaseByNumber).toHaveBeenCalledTimes(2);
    button(root, 'Показать сохранённый снимок').click();
    fixture.detectChanges();
    expect(staffGetTargetSnapshot).toHaveBeenCalledWith('target-1');
    expect(root.querySelector('.snapshot-box')?.textContent).toContain('<script>alert(1)</script>');
    expect(root.querySelector('.snapshot-box script')).toBeNull();
  });
});
