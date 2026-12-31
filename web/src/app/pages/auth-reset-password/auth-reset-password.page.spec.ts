import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { AuthResetPasswordPageComponent } from './auth-reset-password.page';

describe('AuthResetPasswordPageComponent', () => {
  let resetPassword: ReturnType<typeof vi.fn>;

  async function setup(params: Record<string, string>) {
    resetPassword = vi.fn(() => of({ reset: true }));
    await TestBed.configureTestingModule({
      imports: [AuthResetPasswordPageComponent],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { queryParamMap: convertToParamMap(params) } },
        },
        { provide: AuthService, useValue: { resetPassword } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(AuthResetPasswordPageComponent);
    fixture.detectChanges();
    return fixture;
  }

  it('keeps the form unavailable without a complete token and links to forgot-password', async () => {
    const fixture = await setup({});
    expect(resetPassword).not.toHaveBeenCalled();
    expect((fixture.nativeElement as HTMLElement).querySelector('form')).toBeNull();
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('a[href="/forgot-password"]'),
    ).not.toBeNull();
    expect(fixture.nativeElement.textContent).toContain('Ссылка для сброса неполная');
  });

  it('submits the token through the service and shows session revocation notice', async () => {
    const fixture = await setup({ userId: 'user-1', token: 'reset-token' });
    fixture.componentInstance.form.controls.newPassword.setValue('new-fifteen-char-password');
    fixture.componentInstance.submit();
    fixture.detectChanges();

    expect(resetPassword).toHaveBeenCalledWith(
      'user-1',
      'reset-token',
      'new-fifteen-char-password',
    );
    expect(fixture.nativeElement.textContent).toContain(
      'Пароль обновлён. Старые сессии завершены.',
    );
    expect((fixture.nativeElement as HTMLElement).querySelector('a[href="/login"]')).not.toBeNull();
  });
});
