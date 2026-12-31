import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AccountDto } from '../../core/auth/auth.models';
import { AuthService } from '../../core/auth/auth.service';
import { PublicMemoryBookEntryDto } from '../../core/moderation/moderation.models';
import { MemoryBookApiService } from './memory-book-api.service';
import { MemoryBookComponent } from './memory-book.component';

const approved: PublicMemoryBookEntryDto = {
  id: 'entry-1', authorDisplayName: 'Читатель',
  text: 'Проверенное воспоминание <script>alert(1)</script>', createdAt: '2026-12-30T10:00:00Z',
};

describe('MemoryBookComponent', () => {
  let getApproved: ReturnType<typeof vi.fn>;
  let submitEntry: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    getApproved = vi.fn(() => of({ items: [approved] }));
    submitEntry = vi.fn(() => of({ status: 'pending', message: 'ok' }));
  });

  async function setup(account: AccountDto | null = null) {
    await TestBed.configureTestingModule({
      imports: [MemoryBookComponent],
      providers: [
        provideRouter([]),
        { provide: MemoryBookApiService, useValue: { getApproved, submit: submitEntry } },
        { provide: AuthService, useValue: { account: signal(account), sessionLoaded: signal(true) } },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(MemoryBookComponent);
    fixture.detectChanges();
    return fixture;
  }

  const account: AccountDto = {
    userId: 'user-1', email: 'reader@example.org', displayName: 'Читатель', roles: ['User'],
    emailConfirmed: true, twoFactorEnabled: false,
  };

  it('renders approved entries as text and offers login to a guest', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelectorAll('.memory-book-text')).toHaveLength(1);
    expect(root.textContent).toContain('Проверенное воспоминание <script>alert(1)</script>');
    expect(root.querySelector('.memory-book-text script')).toBeNull();
    expect(root.querySelector('#memory-book-text-input')).toBeNull();
    expect(root.textContent).toContain('Войти, чтобы оставить запись');
  });

  it('handles public list failure without breaking the memorial section', async () => {
    getApproved.mockReturnValue(throwError(() => new Error('offline')));
    const fixture = await setup(account);
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Не удалось загрузить записи книги памяти');
    expect((fixture.nativeElement as HTMLElement).querySelector('#memory-book-text-input')).not.toBeNull();
  });

  it('keeps a 202 submission out of the public approved list', async () => {
    const fixture = await setup(account);
    const root = fixture.nativeElement as HTMLElement;
    const text = root.querySelector<HTMLTextAreaElement>('#memory-book-text-input')!;
    text.value = 'Новая запись, которая ждёт проверки';
    text.dispatchEvent(new Event('input', { bubbles: true }));
    root.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    fixture.detectChanges();
    expect(submitEntry).toHaveBeenCalledTimes(1);
    expect(root.querySelectorAll('.memory-book-text')).toHaveLength(1);
    expect(root.textContent).not.toContain('Новая запись, которая ждёт проверки');
    expect(root.textContent).toContain('ожидает проверки модератором');
  });

  it('validates minimum length without calling the API', async () => {
    const fixture = await setup(account);
    const root = fixture.nativeElement as HTMLElement;
    const text = root.querySelector<HTMLTextAreaElement>('#memory-book-text-input')!;
    text.value = 'Мало';
    text.dispatchEvent(new Event('input', { bubbles: true }));
    root.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
    fixture.detectChanges();
    expect(submitEntry).not.toHaveBeenCalled();
    expect(root.textContent).toContain('от 10 до 2000 символов');
  });
});
