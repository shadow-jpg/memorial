import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  ViewChild,
  computed,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { CopyrightApiService } from '../../core/moderation/copyright-api.service';
import {
  CopyrightDeclarationDto,
  SubmitCopyrightCaseRequest,
  SubmitCopyrightCaseResponse,
} from '../../core/moderation/copyright.models';
import { SeoService } from '../../core/seo/seo.service';
import { apiErrorMessage, newOperationKey } from '../../features/copyright/copyright-ui.utils';

interface CopyrightFormState {
  claimedWorkTitle: string;
  claimedWorkAuthor: string;
  firstPublicationSource: string;
  rightsBasis: string;
  registrationInfo: string;
  licenseInfo: string;
  claimantPublicName: string;
  claimantEmail: string;
  claimantPhone: string;
  claimantAddress: string;
  jurisdictionProfile: 'general' | 'dmca';
  goodFaithConfirmed: boolean;
  authorityConfirmed: boolean;
  sharingSummaryConfirmed: boolean;
  declarationSignature: string;
}

interface TargetFormRow {
  key: string;
  url: string;
  fragmentDescription: string;
}

interface EvidenceFormRow {
  key: string;
  url: string;
  description: string;
}

type TextField = {
  [Key in keyof CopyrightFormState]: CopyrightFormState[Key] extends string ? Key : never;
}[keyof CopyrightFormState];
type BooleanField = 'goodFaithConfirmed' | 'authorityConfirmed' | 'sharingSummaryConfirmed';

function emptyForm(): CopyrightFormState {
  return {
    claimedWorkTitle: '',
    claimedWorkAuthor: '',
    firstPublicationSource: '',
    rightsBasis: '',
    registrationInfo: '',
    licenseInfo: '',
    claimantPublicName: '',
    claimantEmail: '',
    claimantPhone: '',
    claimantAddress: '',
    jurisdictionProfile: 'general',
    goodFaithConfirmed: false,
    authorityConfirmed: false,
    sharingSummaryConfirmed: false,
    declarationSignature: '',
  };
}

@Component({
  selector: 'app-copyright-new-page',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './copyright-new.page.html',
  styleUrl: './copyright-new.page.css',
})
export class CopyrightNewPageComponent {
  private readonly api = inject(CopyrightApiService);
  protected readonly form = signal<CopyrightFormState>(emptyForm());
  protected readonly targets = signal<TargetFormRow[]>([
    { key: newOperationKey(), url: '', fragmentDescription: '' },
  ]);
  protected readonly evidenceReferences = signal<EvidenceFormRow[]>([]);
  protected readonly declaration = signal<CopyrightDeclarationDto | null>(null);
  protected readonly declarationError = signal(false);
  protected readonly fieldErrors = signal<Record<string, string>>({});
  protected readonly errorSummary = signal('');
  protected readonly serverError = signal('');
  protected readonly visibleError = computed(() => this.errorSummary() || this.serverError());
  protected readonly isSubmitting = signal(false);
  protected readonly honeypotWebsite = signal('');
  protected readonly idempotencyKey = signal(newOperationKey());
  protected readonly submissionResult = signal<SubmitCopyrightCaseResponse | null>(null);

  @ViewChild('errorSummary') private errorSummaryElement?: ElementRef<HTMLElement>;

  constructor() {
    const seo = inject(SeoService);
    seo.setMeta({
      title: 'Жалоба на нарушение авторских прав',
      description: 'Доступная без регистрации форма жалобы на нарушение авторских прав на Memorial.',
      canonicalUrl: seo.absoluteUrl('/copyright/new'),
      robots: 'index, follow',
    });
    this.reloadDeclaration();
  }

  protected reloadDeclaration(): void {
    this.declarationError.set(false);
    this.api.getDeclaration().subscribe({
      next: (declaration) => this.declaration.set(declaration),
      error: () => {
        this.declaration.set(null);
        this.declarationError.set(true);
      },
    });
  }

  protected updateField(field: TextField | BooleanField, event: Event): void {
    const target = event.target as HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement;
    const value = target instanceof HTMLInputElement && target.type === 'checkbox'
      ? target.checked
      : target.value;
    this.form.update((current) => ({ ...current, [field]: value }));
    this.clearFieldError(field === 'goodFaithConfirmed' || field === 'authorityConfirmed' || field === 'sharingSummaryConfirmed'
      ? 'declarations'
      : field);
  }

  protected updateHoneypot(event: Event): void {
    this.honeypotWebsite.set((event.target as HTMLInputElement).value);
  }

  protected addTarget(): void {
    if (this.targets().length >= 20) return;
    this.targets.update((items) => [
      ...items,
      { key: newOperationKey(), url: '', fragmentDescription: '' },
    ]);
  }

  protected removeTarget(index: number): void {
    this.targets.update((items) => items.filter((_, itemIndex) => itemIndex !== index));
  }

  protected updateTarget(index: number, field: 'url' | 'fragmentDescription', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
    this.targets.update((items) => items.map((item, itemIndex) =>
      itemIndex === index ? { ...item, [field]: value } : item));
    this.clearFieldError('targets');
  }

  protected addEvidence(): void {
    this.evidenceReferences.update((items) => [
      ...items,
      { key: newOperationKey(), url: '', description: '' },
    ]);
  }

  protected removeEvidence(index: number): void {
    this.evidenceReferences.update((items) => items.filter((_, itemIndex) => itemIndex !== index));
  }

  protected updateEvidence(index: number, field: 'url' | 'description', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
    this.evidenceReferences.update((items) => items.map((item, itemIndex) =>
      itemIndex === index ? { ...item, [field]: value } : item));
  }

  protected submit(event: Event): void {
    event.preventDefault();
    if (this.isSubmitting()) return;
    this.serverError.set('');
    if (!this.validate()) {
      this.errorSummaryElement?.nativeElement.focus();
      return;
    }
    const declaration = this.declaration();
    if (!declaration) return;
    const form = this.form();
    const body: SubmitCopyrightCaseRequest = {
      claimantPublicName: form.claimantPublicName.trim(),
      claimantEmail: form.claimantEmail.trim(),
      claimantPhone: this.optional(form.claimantPhone),
      claimantAddress: this.optional(form.claimantAddress),
      claimedWorkTitle: form.claimedWorkTitle.trim(),
      claimedWorkAuthor: this.optional(form.claimedWorkAuthor),
      firstPublicationSource: form.firstPublicationSource.trim(),
      rightsBasis: form.rightsBasis.trim(),
      registrationInfo: this.optional(form.registrationInfo),
      licenseInfo: this.optional(form.licenseInfo),
      targets: this.targets().map((target) => ({
        url: target.url.trim(),
        fragmentDescription: this.optional(target.fragmentDescription),
      })),
      evidenceReferences: this.evidenceReferences()
        .filter((item) => item.url.trim())
        .map((item) => ({ url: item.url.trim(), description: this.optional(item.description) })),
      declarationVersion: declaration.version,
      declarationSignature: form.declarationSignature.trim(),
      goodFaithConfirmed: form.goodFaithConfirmed,
      authorityConfirmed: form.authorityConfirmed,
      sharingSummaryConfirmed: form.sharingSummaryConfirmed,
      jurisdictionProfile: form.jurisdictionProfile,
      website: this.honeypotWebsite(),
    };
    this.isSubmitting.set(true);
    this.api.submitCase(body, this.idempotencyKey()).subscribe({
      next: (result) => {
        this.isSubmitting.set(false);
        this.submissionResult.set(result);
        this.idempotencyKey.set(newOperationKey());
      },
      error: (error: HttpErrorResponse) => {
        this.isSubmitting.set(false);
        this.serverError.set(apiErrorMessage(error, 'Не удалось отправить жалобу. Проверьте поля и повторите.'));
        this.errorSummaryElement?.nativeElement.focus();
      },
    });
  }

  protected resetForm(): void {
    this.form.set(emptyForm());
    this.targets.set([{ key: newOperationKey(), url: '', fragmentDescription: '' }]);
    this.evidenceReferences.set([]);
    this.honeypotWebsite.set('');
    this.fieldErrors.set({});
    this.errorSummary.set('');
    this.serverError.set('');
    this.submissionResult.set(null);
    this.idempotencyKey.set(newOperationKey());
  }

  private validate(): boolean {
    const form = this.form();
    const errors: Record<string, string> = {};
    if (form.claimedWorkTitle.trim().length === 0) errors['claimedWorkTitle'] = 'Укажите название оригинала.';
    if (form.firstPublicationSource.trim().length === 0) errors['firstPublicationSource'] = 'Укажите источник оригинала.';
    if (form.rightsBasis.trim().length === 0) errors['rightsBasis'] = 'Опишите основание ваших прав.';
    if (form.claimantPublicName.trim().length < 2) errors['claimantPublicName'] = 'Укажите публичное имя (не менее 2 символов).';
    if (!/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(form.claimantEmail.trim())) errors['claimantEmail'] = 'Введите корректный email.';
    if (!this.targets().some((target) => target.url.trim())) errors['targets'] = 'Добавьте хотя бы один точный URL на Memorial.';
    if (!form.goodFaithConfirmed || !form.authorityConfirmed || !form.sharingSummaryConfirmed) {
      errors['declarations'] = 'Необходимо подтвердить все декларации.';
    }
    if (form.declarationSignature.trim().length < 2) errors['declarationSignature'] = 'Введите подпись (не менее 2 символов).';
    if (!this.declaration()) errors['declaration'] = 'Сначала загрузите текст деклараций.';
    this.fieldErrors.set(errors);
    this.errorSummary.set(Object.keys(errors).length
      ? 'Проверьте выделенные поля: жалоба не отправлена. Необходимо заполнить обязательные сведения и подтвердить все декларации.'
      : '');
    return Object.keys(errors).length === 0;
  }

  private clearFieldError(field: string): void {
    if (!this.fieldErrors()[field]) return;
    this.fieldErrors.update((errors) => {
      const next = { ...errors };
      delete next[field];
      return next;
    });
  }

  private optional(value: string): string | null {
    return value.trim() || null;
  }
}
