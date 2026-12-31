import { HttpErrorResponse } from '@angular/common/http';
import { computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AccountDto, UserSessionDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { AccountSecurityPageComponent } from './account-security.page';

const sessions: UserSessionDto[] = [
  {
    id: 'current',
    createdAt: '2026-12-01T10:00:00Z',
    lastSeenAt: '2026-12-31T10:00:00Z',
    expiresAt: '2027-01-10T10:00:00Z',
    current: true,
    userAgent: 'Firefox на Windows',
  },
  {
    id: 'other',
    createdAt: '2026-12-15T10:00:00Z',
    lastSeenAt: '2026-12-30T10:00:00Z',
    expiresAt: '2027-01-05T10:00:00Z',
    current: false,
    userAgent: null,
  },
];

function makeAccount(roles: string[] = ['User'], twoFactorEnabled = false): AccountDto {
  return {
    userId: 'user-1',
    email: 'reader@example.com',
    displayName: 'Читатель',
    roles,
    emailConfirmed: true,
    twoFactorEnabled,
  };
}

describe('AccountSecurityPageComponent', () => {
  let account: ReturnType<typeof signal<AccountDto | null>>;
  let loadSession: ReturnType<typeof vi.fn>;
  let listSessions: ReturnType<typeof vi.fn>;
  let revokeSession: ReturnType<typeof vi.fn>;
  let mfaSetup: ReturnType<typeof vi.fn>;
  let mfaEnable: ReturnType<typeof vi.fn>;
  let mfaDisable: ReturnType<typeof vi.fn>;
  let reauthenticate: ReturnType<typeof vi.fn>;

  async function setup(currentAccount: AccountDto | null) {
    account = signal<AccountDto | null>(currentAccount);
    loadSession = vi.fn(() => of({ authenticated: account() !== null, account: account() }));
    listSessions = vi.fn(() => of(sessions));
    revokeSession = vi.fn(() => of(void 0));
    mfaSetup = vi.fn(() => of({ sharedKey: 'BASE32KEY', otpauthUri: 'otpauth://totp/Memorial' }));
    mfaEnable = vi.fn(() =>
      of({
        status: 'enabled',
        account: makeAccount(['User'], true),
        recoveryCodes: ['recovery-one'],
      }),
    );
    mfaDisable = vi.fn(() => of({ status: 'disabled' }));
    reauthenticate = vi.fn(() =>
      of({ reauthToken: 'do-not-render-this-token', expiresAt: '2026-12-31T12:30:00Z' }),
    );
    await TestBed.configureTestingModule({
      imports: [AccountSecurityPageComponent],
      providers: [
        provideRouter([]),
        {
          provide: AuthService,
          useValue: {
            account,
            sessionLoaded: signal(true),
            isAdmin: computed(() => account()?.roles.includes('Admin') ?? false),
            loadSession,
            sessions: listSessions,
            revokeSession,
            mfaSetup,
            mfaEnable,
            mfaDisable,
            reauthenticate,
          },
        },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(AccountSecurityPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('offers login to a guest without loading sessions', async () => {
    const fixture = await setup(null);
    expect(fixture.nativeElement.textContent).toContain('Для управления безопасностью нужно войти');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('a[href^="/login"]'),
    ).not.toBeNull();
    expect(listSessions).not.toHaveBeenCalled();
  });

  it('renders MFA status and sessions, and revokes another session through the service', async () => {
    const fixture = await setup(makeAccount());
    expect(fixture.nativeElement.textContent).toContain('Выключена');
    expect(fixture.nativeElement.textContent).toContain('Firefox на Windows');
    expect(fixture.nativeElement.textContent).toContain('Неизвестное устройство');
    expect(fixture.nativeElement.textContent).toContain('Текущая сессия');

    const revoke = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button'),
    ).find((button) => button.textContent?.trim() === 'Завершить сессию');
    revoke?.click();
    fixture.detectChanges();
    expect(revokeSession).toHaveBeenCalledWith('other');
    expect(listSessions).toHaveBeenCalledTimes(2);
  });

  it('explains the admin MFA disable prohibition on 403', async () => {
    const fixture = await setup(makeAccount(['Admin'], true));
    mfaDisable.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 403 })));
    fixture.componentInstance.mfaDisableForm.controls.code.setValue('123456');
    fixture.componentInstance.disableMfa();
    fixture.detectChanges();

    expect(mfaDisable).toHaveBeenCalledWith('123456');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[role="alert"]')?.textContent,
    ).toContain('Для администраторов отключение двухфакторной защиты запрещено.');
  });

  it('clears reauthentication password and renders expiry but never the reauth token', async () => {
    const fixture = await setup(makeAccount());
    fixture.componentInstance.reauthForm.controls.password.setValue('current-password');
    fixture.componentInstance.reauthenticate();
    fixture.detectChanges();

    expect(reauthenticate).toHaveBeenCalledWith('current-password');
    expect(fixture.componentInstance.reauthForm.controls.password.value).toBe('');
    expect(fixture.nativeElement.textContent).toContain('Подтверждено до');
    expect(fixture.nativeElement.textContent).not.toContain('do-not-render-this-token');
  });
});
