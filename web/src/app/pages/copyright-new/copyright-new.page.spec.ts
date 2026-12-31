import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { CopyrightApiService } from '../../core/moderation/copyright-api.service';
import { SubmitCopyrightCaseResponse } from '../../core/moderation/copyright.models';
import { CopyrightNewPageComponent } from './copyright-new.page';

const accepted: SubmitCopyrightCaseResponse = {
  caseNumber: 'CR-ABCDEF0123456789ABCD',
  status: 'received',
  message: 'Принято',
  confirmationRequired: true,
};

describe('CopyrightNewPageComponent', () => {
  let submitCase: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    submitCase = vi.fn(() => of(accepted));
  });

  async function setup() {
    await TestBed.configureTestingModule({
      imports: [CopyrightNewPageComponent],
      providers: [
        provideRouter([]),
        {
          provide: CopyrightApiService,
          useValue: {
            getDeclaration: () => of({
              version: '1.0',
              text: 'Канонический текст деклараций добросовестности.',
              sharingNotice: 'Приватные контакты защищены сервером.',
            }),
            submitCase,
          },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(CopyrightNewPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  function input(root: HTMLElement, selector: string, value: string): void {
    const field = root.querySelector<HTMLInputElement | HTMLTextAreaElement>(selector)!;
    field.value = value;
    field.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function fillValid(root: HTMLElement): void {
    input(root, '#claimed-work-title', 'Оригинальная книга');
    input(root, '#first-publication-source', 'Издательство, 2020');
    input(root, '#rights-basis', 'Я автор оригинального произведения');
    input(root, '#claimant-public-name', 'Правообладатель Тестовый');
    input(root, '#claimant-email', 'rights@example.org');
    input(root, 'input[name="targetUrl0"]', '/works/disputed-book');
    input(root, '#declaration-signature', 'Правообладатель Тестовый');
    root.querySelector<HTMLInputElement>('#good-faith')!.click();
    root.querySelector<HTMLInputElement>('#authority')!.click();
    root.querySelector<HTMLInputElement>('#sharing-confirmed')!.click();
  }

  function submit(root: HTMLElement): Event {
    const event = new Event('submit', { bubbles: true, cancelable: true });
    root.querySelector('form')!.dispatchEvent(event);
    return event;
  }

  it('shows sharing privacy, declaration, honeypot and labels before submission', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('Какие ваши данные получит другая сторона');
    expect(root.textContent).toContain('email, телефон, почтовый адрес');
    expect(root.textContent).toContain('Версия текста деклараций: 1.0');
    expect(root.querySelector('#copyright-jurisdiction')).not.toBeNull();
    expect(root.querySelector('#copyright-website-hp')?.getAttribute('tabindex')).toBe('-1');
    expect(root.querySelector('.hp-field')?.getAttribute('aria-hidden')).toBe('true');
    expect(root.querySelector('iframe[src*="recaptcha"]')).toBeNull();
    const controls = Array.from(root.querySelectorAll<HTMLInputElement | HTMLTextAreaElement | HTMLSelectElement>('input, textarea, select'));
    for (const control of controls) {
      const labelled = (control.labels?.length ?? 0) > 0 || control.hasAttribute('aria-label') || control.hasAttribute('aria-labelledby');
      expect(labelled, `Unlabelled control: ${control.id}`).toBe(true);
    }
  });

  it('blocks invalid submission, sets aria-invalid and focuses the error summary', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    const event = submit(root);
    fixture.detectChanges();
    expect(event.defaultPrevented).toBe(true);
    expect(submitCase).not.toHaveBeenCalled();
    expect(root.querySelector('.error-summary')?.textContent).toContain('жалоба не отправлена');
    expect(root.querySelector('#good-faith')?.getAttribute('aria-invalid')).toBe('true');
    expect(root.querySelector('#claimed-work-title')?.getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement).toBe(root.querySelector('.error-summary'));
  });

  it('submits the contract body without UI keys and renders 202 without private tokens', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    fillValid(root);
    submit(root);
    fixture.detectChanges();
    expect(submitCase).toHaveBeenCalledTimes(1);
    const [body] = submitCase.mock.calls[0];
    expect(body.declarationVersion).toBe('1.0');
    expect(body.jurisdictionProfile).toBe('general');
    expect(body.targets[0]).toEqual({ url: '/works/disputed-book', fragmentDescription: null });
    expect(body.targets[0]).not.toHaveProperty('key');
    expect(body.goodFaithConfirmed).toBe(true);
    expect(root.textContent).toContain('Жалоба принята к обработке');
    expect(root.textContent).toContain('Это не решение о нарушении авторских прав');
    expect(root.textContent).toContain('CR-ABCDEF0123456789ABCD');
    expect(root.querySelector('a[href="/copyright/case/CR-ABCDEF0123456789ABCD"]')).not.toBeNull();
    expect(root.innerHTML).not.toContain('accessToken');
  });

  it('reuses the same idempotency key after a network failure', async () => {
    submitCase
      .mockImplementationOnce(() => throwError(() => new HttpErrorResponse({ status: 0 })))
      .mockImplementationOnce(() => of(accepted));
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    fillValid(root);
    submit(root);
    fixture.detectChanges();
    submit(root);
    fixture.detectChanges();
    expect(submitCase).toHaveBeenCalledTimes(2);
    expect(submitCase.mock.calls[0][1]).toBe(submitCase.mock.calls[1][1]);
    expect(root.textContent).toContain('Жалоба принята к обработке');
  });
});
