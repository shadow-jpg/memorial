import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AccountDto, LoginResponse } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { AuthLoginPageComponent } from './auth-login.page';

const account: AccountDto = {
  userId: 'user-1',
  email: 'reader@example.com',
  displayName: 'Читатель',
  roles: ['User'],
  emailConfirmed: true,
  twoFactorEnabled: true,
};

function authenticated(): LoginResponse {
  return { status: 'authenticated', account, mfaTicket: null, expiresAt: null };
}

describe('AuthLoginPageComponent', () => {
  let login: ReturnType<typeof vi.fn>;
  let mfaVerify: ReturnType<typeof vi.fn>;
  let mfaRecovery: ReturnType<typeof vi.fn>;
  let mfaSetup: ReturnType<typeof vi.fn>;
  let mfaEnable: ReturnType<typeof vi.fn>;
  let resendConfirmation: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.spyOn>;

  async function setup(returnUrl: string | null = null) {
    await TestBed.configureTestingModule({
      imports: [AuthLoginPageComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: { queryParamMap: convertToParamMap(returnUrl ? { returnUrl } : {}) },
          },
        },
        {
          provide: AuthService,
          useValue: { login, mfaVerify, mfaRecovery, mfaSetup, mfaEnable, resendConfirmation },
        },
      ],
    }).compileComponents();
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const fixture = TestBed.createComponent(AuthLoginPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  function fillCredentials(
    fixture: ReturnType<typeof TestBed.createComponent<AuthLoginPageComponent>>,
  ): void {
    fixture.componentInstance.credentialsForm.setValue({
      email: 'reader@example.com',
      password: 'fifteen-chars-long',
      rememberMe: false,
    });
  }

  function submit(
    fixture: ReturnType<typeof TestBed.createComponent<AuthLoginPageComponent>>,
  ): void {
    (fixture.nativeElement as HTMLElement)
      .querySelector('form')!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    fixture.detectChanges();
  }

  beforeEach(() => {
    login = vi.fn();
    mfaVerify = vi.fn();
    mfaRecovery = vi.fn();
    mfaSetup = vi.fn();
    mfaEnable = vi.fn();
    resendConfirmation = vi.fn(() =>
      of({ message: 'Если адрес можно использовать, письмо отправлено.' }),
    );
  });

  it('shows a generic credential error without account enumeration', async () => {
    login.mockReturnValue(
      throwError(
        () => new HttpErrorResponse({ status: 401, error: { detail: 'Пользователь не найден' } }),
      ),
    );
    const fixture = await setup();
    fillCredentials(fixture);
    submit(fixture);

    const alert = (fixture.nativeElement as HTMLElement).querySelector('[role="alert"]');
    expect(alert?.textContent).toContain('Неверный email или пароль.');
    expect(alert?.textContent).not.toContain('Пользователь не найден');
    expect(fixture.nativeElement.textContent).not.toContain('Пользователь не найден');
  });

  it('uses current-password and an accessible show-password toggle', async () => {
    const fixture = await setup();
    const password = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      '#login-password',
    )!;
    const toggle = (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
      '[aria-controls="login-password"]',
    )!;
    expect(password.autocomplete).toBe('current-password');
    expect(password.type).toBe('password');
    expect(toggle.type).toBe('button');
    expect(toggle.getAttribute('aria-pressed')).toBe('false');

    toggle.click();
    fixture.detectChanges();
    expect(password.type).toBe('text');
    expect(toggle.getAttribute('aria-pressed')).toBe('true');
  });

  it('moves to one-field MFA, permits paste and normalizes the complete code', async () => {
    login.mockReturnValue(
      of({
        status: 'mfaRequired',
        account: null,
        mfaTicket: 'ticket-1',
        expiresAt: '2099-01-01T00:00:00Z',
      }),
    );
    mfaVerify.mockReturnValue(of(authenticated()));
    const fixture = await setup('/library');
    fillCredentials(fixture);
    submit(fixture);

    const otp = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      '#mfa-code',
    )!;
    expect(otp).not.toBeNull();
    expect(otp.autocomplete).toBe('one-time-code');
    expect(otp.inputMode).toBe('numeric');
    expect((fixture.nativeElement as HTMLElement).querySelector('#login-password')).toBeNull();
    const paste = new Event('paste', { bubbles: true, cancelable: true });
    otp.dispatchEvent(paste);
    expect(paste.defaultPrevented).toBe(false);

    fixture.componentInstance.mfaForm.controls.code.setValue('123- 456');
    mfaVerify.mockReturnValue(of(authenticated()));
    submit(fixture);
    expect(mfaVerify).toHaveBeenCalledWith('ticket-1', '123456');
    expect(navigate).toHaveBeenCalledWith('/library');
  });

  it('offers resend for both the email confirmation error and a neutral response', async () => {
    login.mockReturnValue(
      throwError(
        () => new HttpErrorResponse({ status: 403, error: { code: 'email_not_confirmed' } }),
      ),
    );
    const fixture = await setup();
    fillCredentials(fixture);
    submit(fixture);

    const resend = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button'),
    ).find((button) => button.textContent?.includes('Отправить письмо подтверждения повторно'));
    expect(resend).toBeDefined();
    resend?.click();
    fixture.detectChanges();
    expect(resendConfirmation).toHaveBeenCalledWith('reader@example.com');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[role="status"]')?.textContent,
    ).toContain('Если адрес можно использовать');
  });

  it('shows recovery codes after mandatory MFA setup without immediate navigation', async () => {
    login.mockReturnValue(
      of({
        status: 'mfaSetupRequired',
        account: null,
        mfaTicket: 'setup-ticket',
        expiresAt: '2099-01-01T00:00:00Z',
      }),
    );
    mfaSetup.mockReturnValue(of({ sharedKey: 'BASE32KEY', otpauthUri: 'otpauth://totp/Memorial' }));
    mfaEnable.mockReturnValue(
      of({ status: 'authenticated', account, recoveryCodes: ['recovery-one', 'recovery-two'] }),
    );
    const fixture = await setup();
    fillCredentials(fixture);
    submit(fixture);

    expect(mfaSetup).toHaveBeenCalledWith('setup-ticket');
    expect(fixture.nativeElement.textContent).toContain('BASE32KEY');
    fixture.componentInstance.setupForm.controls.code.setValue('123456');
    fixture.componentInstance.enableMfa();
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('Сохраните резервные коды');
    expect(fixture.nativeElement.textContent).toContain('recovery-one');
    expect(navigate).not.toHaveBeenCalled();
    const continueButton = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button'),
    ).find((button) => button.textContent?.includes('Я сохранил коды'));
    continueButton?.click();
    expect(navigate).toHaveBeenCalledWith('/');
  });
});
