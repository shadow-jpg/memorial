import { PLATFORM_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { AuthConfirmEmailPageComponent } from './auth-confirm-email.page';

describe('AuthConfirmEmailPageComponent', () => {
  let confirmEmail: ReturnType<typeof vi.fn>;
  let resendConfirmation: ReturnType<typeof vi.fn>;

  async function setup(params: Record<string, string>, platform: 'browser' | 'server' = 'browser') {
    confirmEmail = vi.fn(() => of({ confirmed: true, message: 'Email подтверждён.' }));
    resendConfirmation = vi.fn(() =>
      of({ message: 'Если адрес можно использовать, письмо отправлено.' }),
    );
    await TestBed.configureTestingModule({
      imports: [AuthConfirmEmailPageComponent],
      providers: [
        provideRouter([]),
        { provide: PLATFORM_ID, useValue: platform },
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { queryParamMap: convertToParamMap(params) } },
        },
        { provide: AuthService, useValue: { confirmEmail, resendConfirmation } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(AuthConfirmEmailPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('does not make a blind request without token and offers resend instead', async () => {
    const fixture = await setup({});
    expect(confirmEmail).not.toHaveBeenCalled();
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('#confirm-resend-email'),
    ).not.toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Ссылка не содержит параметров');
  });

  it('does not auto-consume the token during SSR and confirms only after a click', async () => {
    const fixture = await setup({ userId: 'user-1', token: 'one-time-token' }, 'server');
    expect(confirmEmail).not.toHaveBeenCalled();
    const button = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button'),
    ).find((candidate) => candidate.textContent?.trim() === 'Подтвердить email');
    expect(button).toBeDefined();

    button?.click();
    fixture.detectChanges();
    expect(confirmEmail).toHaveBeenCalledWith('user-1', 'one-time-token');
    expect(fixture.nativeElement.textContent).toContain('Email подтверждён.');
    expect((fixture.nativeElement as HTMLElement).querySelector('a[href="/login"]')).not.toBeNull();
  });
});
