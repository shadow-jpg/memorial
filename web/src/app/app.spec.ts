import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { App } from './app';
import { AccountDto } from './core/auth/auth.models';
import { AuthService } from './core/auth/auth.service';

const account: AccountDto = {
  userId: 'user-1',
  email: 'reader@example.com',
  displayName: 'Читатель',
  roles: ['User'],
  emailConfirmed: true,
  twoFactorEnabled: false,
};

describe('App shell', () => {
  let currentAccount: ReturnType<typeof signal<AccountDto | null>>;
  let sessionLoaded: ReturnType<typeof signal<boolean>>;
  let loadSession: ReturnType<typeof vi.fn>;
  let logout: ReturnType<typeof vi.fn>;

  beforeEach(async () => {
    localStorage.clear();
    document.documentElement.setAttribute('data-theme', 'light');
    currentAccount = signal<AccountDto | null>(null);
    sessionLoaded = signal(false);
    loadSession = vi.fn(() => {
      sessionLoaded.set(true);
      return of({ authenticated: currentAccount() !== null, account: currentAccount() });
    });
    logout = vi.fn(() => {
      currentAccount.set(null);
      return of(void 0);
    });
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter([]),
        {
          provide: AuthService,
          useValue: {
            account: currentAccount,
            sessionLoaded,
            loadSession,
            logout,
          },
        },
      ],
    }).compileComponents();
  });

  it('renders an accessible skip link targeting focusable main content', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const element: HTMLElement = fixture.nativeElement;

    const skipLink = element.querySelector<HTMLAnchorElement>('a.skip-link');
    expect(skipLink?.getAttribute('href')).toBe('#main-content');
    expect(skipLink?.textContent?.trim()).toBe('Перейти к содержимому');

    const main = element.querySelector<HTMLElement>('main#main-content');
    expect(main?.getAttribute('tabindex')).toBe('-1');
    expect(loadSession).toHaveBeenCalledOnce();
  });

  it('renders primary navigation, theme toggle and footer links as native links/buttons', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const element: HTMLElement = fixture.nativeElement;

    const nav = element.querySelector('nav[aria-label="Основная навигация"]');
    expect(nav).not.toBeNull();
    const navHrefs = Array.from(nav?.querySelectorAll('a') ?? []).map((a) =>
      a.getAttribute('href'),
    );
    expect(navHrefs).toEqual(['/catalog', '/memorial', '/library']);

    expect(element.querySelectorAll('a[href="/login"]')).toHaveLength(1);
    expect(element.querySelector('a[href="/login"]')?.textContent?.trim()).toBe('Войти');

    const themeButton = element.querySelector<HTMLButtonElement>('button.theme-toggle');
    expect(themeButton?.type).toBe('button');
    expect(themeButton?.getAttribute('aria-pressed')).toBe('false');

    themeButton?.click();
    fixture.detectChanges();
    expect(themeButton?.getAttribute('aria-pressed')).toBe('true');
    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');

    const footer = element.querySelector('footer');
    for (const href of ['/copyright/new', '/legal/terms', '/legal/privacy']) {
      expect(footer?.querySelector(`a[href="${href}"]`)).not.toBeNull();
    }
  });

  it('shows the account link and logs out through AuthService', () => {
    currentAccount.set(account);
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const element: HTMLElement = fixture.nativeElement;

    expect(element.querySelector('a[href="/account/security"]')?.textContent).toContain('Читатель');
    expect(element.querySelector('a[href="/login"]')).toBeNull();
    const buttons = Array.from(element.querySelectorAll<HTMLButtonElement>('button'));
    buttons.find((button) => button.textContent?.trim() === 'Выйти')?.click();
    fixture.detectChanges();

    expect(logout).toHaveBeenCalledOnce();
    expect(navigate).toHaveBeenCalledWith('/');
    expect(element.querySelector('a[href="/login"]')).not.toBeNull();
  });
});
