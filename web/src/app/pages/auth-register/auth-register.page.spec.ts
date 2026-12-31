import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { AuthRegisterPageComponent } from './auth-register.page';

describe('AuthRegisterPageComponent', () => {
  let register: ReturnType<typeof vi.fn>;
  let resendConfirmation: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    register = vi.fn();
    resendConfirmation = vi.fn(() =>
      of({ message: 'Если адрес можно использовать, письмо отправлено.' }),
    );
    await TestBed.configureTestingModule({
      imports: [AuthRegisterPageComponent],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { register, resendConfirmation } },
      ],
    }).compileComponents();
  });

  it('exposes the 15-character rule, new-password autofill and unrestricted paste', () => {
    const fixture = TestBed.createComponent(AuthRegisterPageComponent);
    fixture.detectChanges();
    const password = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      '#register-password',
    )!;
    expect(
      (fixture.nativeElement as HTMLElement).querySelector('#password-rules')?.textContent,
    ).toContain('Не менее 15 символов');
    expect(password.autocomplete).toBe('new-password');
    expect(password.getAttribute('aria-describedby')).toContain('password-rules');
    const paste = new Event('paste', { bubbles: true, cancelable: true });
    password.dispatchEvent(paste);
    expect(paste.defaultPrevented).toBe(false);
  });

  it('shows the server email-check screen after 202 and can resend neutrally', () => {
    register.mockReturnValue(
      of({
        message: 'Если адрес можно использовать, мы отправили письмо.',
        requiresEmailConfirmation: true,
      }),
    );
    const fixture = TestBed.createComponent(AuthRegisterPageComponent);
    fixture.detectChanges();
    fixture.componentInstance.form.setValue({
      displayName: 'Новый читатель',
      email: 'new@example.com',
      password: 'fifteen-chars-long',
    });
    fixture.componentInstance.submit();
    fixture.detectChanges();

    expect(register).toHaveBeenCalledWith(
      'new@example.com',
      'fifteen-chars-long',
      'Новый читатель',
    );
    expect((fixture.nativeElement as HTMLElement).querySelector('h1')?.textContent).toBe(
      'Проверьте почту',
    );
    expect(fixture.nativeElement.textContent).toContain(
      'Если адрес можно использовать, мы отправили письмо.',
    );
    const resend = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button'),
    ).find((button) => button.textContent?.includes('Повторно отправить письмо'));
    resend?.click();
    fixture.detectChanges();
    expect(resendConfirmation).toHaveBeenCalledWith('new@example.com');
  });
});
