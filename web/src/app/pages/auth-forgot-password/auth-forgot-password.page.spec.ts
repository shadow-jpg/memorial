import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { AuthForgotPasswordPageComponent } from './auth-forgot-password.page';

describe('AuthForgotPasswordPageComponent', () => {
  it('shows the neutral server response without revealing whether the account exists', () => {
    const forgotPassword = vi.fn(() =>
      of({
        message:
          'Если для этого адреса есть учётная запись, мы отправили письмо с инструкциями. Проверьте почту.',
      }),
    );
    TestBed.configureTestingModule({
      imports: [AuthForgotPasswordPageComponent],
      providers: [provideRouter([]), { provide: AuthService, useValue: { forgotPassword } }],
    });
    const fixture = TestBed.createComponent(AuthForgotPasswordPageComponent);
    fixture.detectChanges();
    fixture.componentInstance.form.controls.email.setValue('unknown@example.com');
    fixture.componentInstance.submit();
    fixture.detectChanges();

    expect(forgotPassword).toHaveBeenCalledWith('unknown@example.com');
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('[role="status"]')?.textContent,
    ).toContain('Если для этого адреса есть учётная запись');
    expect(fixture.nativeElement.textContent).not.toContain('не зарегистрирован');
  });
});
