import { DatePipe, Location, DOCUMENT, isPlatformBrowser } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  PLATFORM_ID,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { CopyrightApiService } from '../../core/moderation/copyright-api.service';
import { CasePartyViewDto, SubmitCounterNoticeRequest } from '../../core/moderation/copyright.models';
import { SeoService } from '../../core/seo/seo.service';
import { CopyrightStaffPanelComponent } from '../../features/copyright/copyright-staff-panel.component';
import {
  apiErrorMessage,
  caseStatusLabel,
  counterNoticeStatusLabel,
  extractCaseToken,
  fileSizeLabel,
  isSafeHttpUrl,
  resolutionLabel,
  targetActionLabel,
} from '../../features/copyright/copyright-ui.utils';

@Component({
  selector: 'app-copyright-case-page',
  imports: [DatePipe, RouterLink, CopyrightStaffPanelComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './copyright-case.page.html',
  styleUrl: './copyright-case.page.css',
})
export class CopyrightCasePageComponent {
  private readonly api = inject(CopyrightApiService);
  private lastQueryKey = '';
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoService);
  private readonly location = inject(Location);
  private readonly platformId = inject(PLATFORM_ID);
  private readonly document = inject(DOCUMENT);
  private readonly auth = inject(AuthService);
  protected readonly account = this.auth.account;
  protected readonly caseNumber = signal('');
  protected readonly currentCasePath = computed(() => `/copyright/case/${encodeURIComponent(this.caseNumber())}`);
  protected readonly caseAccessToken = signal<string | null>(null);
  protected readonly confirmToken = signal<string | null>(null);
  protected readonly view = signal<CasePartyViewDto | null>(null);
  protected readonly isLoading = signal(false);
  protected readonly needsAccessToken = signal(false);
  protected readonly tokenDraft = signal('');
  protected readonly serverRender = signal(!isPlatformBrowser(this.platformId));
  protected readonly actionError = signal('');
  protected readonly notice = signal('');
  protected readonly confirmingEmail = signal(false);
  protected readonly emailConfirmationDone = signal(false);
  protected readonly messageDraft = signal('');
  protected readonly sendingMessage = signal(false);
  protected readonly appealDraft = signal('');
  protected readonly submittingAppeal = signal(false);
  protected readonly objectionDraft = signal('');
  protected readonly includeDmcaCounterNotice = signal(false);
  protected readonly dmcaDeclarationsConfirmed = signal(false);
  protected readonly penaltyOfPerjuryConfirmed = signal(false);
  protected readonly jurisdictionConsentConfirmed = signal(false);
  protected readonly counterSignature = signal('');
  protected readonly counterContactEmail = signal('');
  protected readonly submittingObjection = signal(false);
  protected readonly selectedFile = signal<File | null>(null);
  protected readonly uploadingEvidence = signal(false);
  protected readonly staffPanelOpen = signal(false);
  protected readonly canAccessLegalStaff = computed(() => {
    const roles = this.account()?.roles ?? [];
    return roles.includes('LegalReviewer') || roles.includes('Admin');
  });
  readonly caseStatusLabel = caseStatusLabel;
  readonly resolutionLabel = resolutionLabel;
  readonly targetActionLabel = targetActionLabel;
  readonly counterNoticeStatusLabel = counterNoticeStatusLabel;
  readonly isSafeHttpUrl = isSafeHttpUrl;
  readonly fileSizeLabel = fileSizeLabel;

  constructor() {
    const destroyRef = inject(DestroyRef);
    this.applySeo(this.route.snapshot.paramMap.get('publicId') ?? '');
    this.route.paramMap.pipe(takeUntilDestroyed(destroyRef)).subscribe((params) => {
      const number = params.get('publicId') ?? '';
      if (number !== this.caseNumber()) {
        this.caseNumber.set(number);
        this.view.set(null);
        this.caseAccessToken.set(null);
        this.applySeo(number);
      }
      this.handleQuery(this.route.snapshot.queryParamMap);
    });
    this.route.queryParamMap.pipe(takeUntilDestroyed(destroyRef)).subscribe((params) => {
      this.handleQuery(params);
    });
  }

  protected updateTokenDraft(event: Event): void {
    this.tokenDraft.set((event.target as HTMLInputElement).value);
  }

  protected openWithToken(): void {
    const token = extractCaseToken(this.tokenDraft());
    if (!token) return;
    this.caseAccessToken.set(token);
    this.loadView();
  }

  protected loadView(): void {
    if (!isPlatformBrowser(this.platformId) || !this.caseNumber() || this.isLoading()) return;
    this.isLoading.set(true);
    this.actionError.set('');
    this.needsAccessToken.set(false);
    this.api.getCaseView(this.caseNumber(), this.caseAccessToken()).subscribe({
      next: (view) => {
        this.view.set(view);
        this.isLoading.set(false);
        this.tokenDraft.set('');
      },
      error: (error: HttpErrorResponse) => {
        this.isLoading.set(false);
        if (error.status === 401 || error.status === 403) {
          this.needsAccessToken.set(true);
          this.actionError.set(this.caseAccessToken()
            ? 'Токен не подходит к этому делу или у вас нет доступа.'
            : 'Для просмотра дела нужен приватный токен из письма или аккаунт стороны.');
        } else {
          this.actionError.set(apiErrorMessage(error, 'Не удалось загрузить дело. Повторите попытку.'));
        }
      },
    });
  }

  protected confirmEmail(): void {
    const token = this.confirmToken();
    if (!token || this.confirmingEmail()) return;
    this.confirmingEmail.set(true);
    this.actionError.set('');
    this.api.confirmCaseEmail(this.caseNumber(), token).subscribe({
      next: () => {
        this.confirmingEmail.set(false);
        this.emailConfirmationDone.set(true);
        this.view.update((view) => view ? { ...view, claimantEmailConfirmed: true } : view);
        this.notice.set('Email заявителя подтверждён.');
        this.cleanUrl();
      },
      error: (error: HttpErrorResponse) => {
        this.confirmingEmail.set(false);
        this.actionError.set(error.status === 400
          ? 'Ссылка недействительна или срок её действия истёк.'
          : apiErrorMessage(error, 'Не удалось подтвердить email.'));
      },
    });
  }

  protected updateMessageDraft(event: Event): void {
    this.messageDraft.set((event.target as HTMLTextAreaElement).value);
  }

  protected sendMessage(): void {
    const body = this.messageDraft().trim();
    if (!body || this.sendingMessage()) return;
    this.sendingMessage.set(true);
    this.actionError.set('');
    this.api.postCaseMessage(this.caseNumber(), body, this.caseAccessToken()).subscribe({
      next: () => {
        this.sendingMessage.set(false);
        this.messageDraft.set('');
        this.notice.set('Сообщение отправлено.');
        this.isLoading.set(false);
        this.loadView();
      },
      error: (error: HttpErrorResponse) => {
        this.sendingMessage.set(false);
        this.actionError.set(apiErrorMessage(error, 'Не удалось отправить сообщение.'));
      },
    });
  }

  protected updateAppealDraft(event: Event): void {
    this.appealDraft.set((event.target as HTMLTextAreaElement).value);
  }

  protected submitAppeal(): void {
    const text = this.appealDraft().trim();
    if (text.length < 10) {
      this.actionError.set('Текст апелляции должен содержать не менее 10 символов.');
      return;
    }
    if (this.submittingAppeal()) return;
    this.submittingAppeal.set(true);
    this.actionError.set('');
    this.api.submitCaseAppeal(this.caseNumber(), text, this.caseAccessToken()).subscribe({
      next: (result) => {
        this.submittingAppeal.set(false);
        this.appealDraft.set('');
        this.notice.set(`Апелляция передана на рассмотрение специалисту (не автору первоначального решения). Статус: ${result.status}. Ориентир ответа — до 5 рабочих дней.`);
        this.isLoading.set(false);
        this.loadView();
      },
      error: (error: HttpErrorResponse) => {
        this.submittingAppeal.set(false);
        this.actionError.set(apiErrorMessage(error, 'Не удалось отправить апелляцию.'));
      },
    });
  }

  protected updateObjectionDraft(event: Event): void {
    this.objectionDraft.set((event.target as HTMLTextAreaElement).value);
  }

  protected updateDmcaFlag(event: Event): void {
    this.includeDmcaCounterNotice.set((event.target as HTMLInputElement).checked);
  }

  protected updateDmcaDeclaration(kind: 'dmca' | 'penalty' | 'jurisdiction', event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    if (kind === 'dmca') this.dmcaDeclarationsConfirmed.set(checked);
    if (kind === 'penalty') this.penaltyOfPerjuryConfirmed.set(checked);
    if (kind === 'jurisdiction') this.jurisdictionConsentConfirmed.set(checked);
  }

  protected updateCounterSignature(event: Event): void {
    this.counterSignature.set((event.target as HTMLInputElement).value);
  }

  protected updateCounterContactEmail(event: Event): void {
    this.counterContactEmail.set((event.target as HTMLInputElement).value);
  }

  protected submitObjection(): void {
    const objectionText = this.objectionDraft().trim();
    if (objectionText.length < 20) {
      this.actionError.set('Текст возражения должен содержать не менее 20 символов.');
      return;
    }
    if (this.includeDmcaCounterNotice() && (
      !this.dmcaDeclarationsConfirmed() ||
      !this.penaltyOfPerjuryConfirmed() ||
      !this.jurisdictionConsentConfirmed() ||
      !this.counterSignature().trim()
    )) {
      this.actionError.set('Для counter-notice DMCA подтвердите все декларации и укажите подпись.');
      return;
    }
    if (this.submittingObjection()) return;
    const request: SubmitCounterNoticeRequest = {
      objectionText,
      includeDmcaCounterNotice: this.includeDmcaCounterNotice(),
      dmcaDeclarationsConfirmed: this.dmcaDeclarationsConfirmed(),
      penaltyOfPerjuryConfirmed: this.penaltyOfPerjuryConfirmed(),
      jurisdictionConsentConfirmed: this.jurisdictionConsentConfirmed(),
      signature: this.counterSignature().trim() || null,
      contactEmail: this.counterContactEmail().trim() || null,
    };
    this.submittingObjection.set(true);
    this.actionError.set('');
    this.api.submitCounterNotice(this.caseNumber(), request).subscribe({
      next: () => {
        this.submittingObjection.set(false);
        this.objectionDraft.set('');
        this.notice.set('Возражение подано и направлено специалисту на проверку.');
        this.isLoading.set(false);
        this.loadView();
      },
      error: (error: HttpErrorResponse) => {
        this.submittingObjection.set(false);
        this.actionError.set(apiErrorMessage(error, 'Не удалось подать возражение.'));
      },
    });
  }

  protected onEvidenceFileChange(file: File | null): void {
    this.selectedFile.set(file);
  }

  protected uploadEvidence(input: HTMLInputElement): void {
    const file = this.selectedFile();
    if (!file || this.uploadingEvidence()) return;
    this.uploadingEvidence.set(true);
    this.actionError.set('');
    this.api.uploadEvidence(this.caseNumber(), file, this.caseAccessToken()).subscribe({
      next: () => {
        this.uploadingEvidence.set(false);
        this.selectedFile.set(null);
        input.value = '';
        this.notice.set('Доказательство загружено и зафиксировано по SHA-256.');
        this.isLoading.set(false);
        this.loadView();
      },
      error: (error: HttpErrorResponse) => {
        this.uploadingEvidence.set(false);
        this.actionError.set(apiErrorMessage(error, 'Не удалось загрузить доказательство.'));
      },
    });
  }

  protected download(evidenceId: string, fileName: string | null): void {
    this.actionError.set('');
    this.api.downloadEvidence(evidenceId, this.caseAccessToken()).subscribe({
      next: (blob) => {
        if (typeof URL.createObjectURL !== 'function') {
          this.notice.set('Файл получен. В этом браузере автоматическое сохранение недоступно.');
          return;
        }
        const url = URL.createObjectURL(blob);
        const anchor = this.document.createElement('a');
        anchor.href = url;
        anchor.download = fileName || 'evidence';
        anchor.hidden = true;
        this.document.body.appendChild(anchor);
        anchor.click();
        anchor.remove();
        setTimeout(() => URL.revokeObjectURL(url), 0);
      },
      error: (error: HttpErrorResponse) => {
        this.actionError.set(error.status === 401 || error.status === 403
          ? 'Нет права скачивать этот файл или ссылка доступа недействительна.'
          : apiErrorMessage(error, 'Не удалось скачать доказательство.'));
      },
    });
  }

  protected viewerRoleLabel(role: CasePartyViewDto['viewerRole']): string {
    if (role === 'author') return 'Вы просматриваете дело как автор работы';
    if (role === 'claimant') return 'Вы просматриваете дело как заявитель';
    return 'Просмотр специалиста';
  }

  private handleQuery(params: ParamMap): void {
    if (!this.caseNumber()) this.caseNumber.set(this.route.snapshot.paramMap.get('publicId') ?? '');
    const accessToken = params.get('accessToken')?.trim();
    const confirmToken = params.get('confirmToken')?.trim();
    const queryKey = `${this.caseNumber()}|${accessToken ?? ''}|${confirmToken ?? ''}`;
    if (queryKey === this.lastQueryKey) return;
    this.lastQueryKey = queryKey;
    if (accessToken) this.caseAccessToken.set(accessToken);
    if (confirmToken) this.confirmToken.set(confirmToken);
    if ((accessToken || confirmToken) && isPlatformBrowser(this.platformId)) this.cleanUrl();
    if (isPlatformBrowser(this.platformId) && !this.view() && !this.isLoading()) this.loadView();
  }

  private cleanUrl(): void {
    if (!this.caseNumber()) return;
    this.location.replaceState(this.currentCasePath(), '');
  }

  private applySeo(caseNumber: string): void {
    const path = `/copyright/case/${encodeURIComponent(caseNumber)}`;
    this.seo.setMeta({
      title: caseNumber ? `Дело ${caseNumber}` : 'Дело о правах',
      description: 'Приватная страница рассмотрения жалобы на авторские права.',
      canonicalUrl: this.seo.absoluteUrl(path),
      robots: 'noindex, nofollow',
    });
  }
}
