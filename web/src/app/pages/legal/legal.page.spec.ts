import { RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { LegalPageComponent } from './legal.page';

describe('LegalPageComponent', () => {
  async function setup(page: string) {
    const responseInit = { status: 200 };
    await TestBed.configureTestingModule({
      imports: [LegalPageComponent],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ page })) } },
        { provide: RESPONSE_INIT, useValue: responseInit },
      ],
    }).compileComponents();
    const fixture = TestBed.createComponent(LegalPageComponent);
    fixture.detectChanges();
    return { fixture, responseInit };
  }

  it('renders terms with draft warning, operator placeholders and indexable canonical', async () => {
    const { fixture, responseInit } = await setup('terms');
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('h1')?.textContent).toContain('Условия использования');
    expect(root.querySelectorAll('h2').length).toBeGreaterThan(5);
    expect(root.textContent).toContain('черновик до юридической выверки');
    expect(root.textContent).toContain('[указывается оператором до запуска]');
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('index, follow');
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).not.toContain('?');
    expect(responseInit.status).toBe(200);
  });

  it('renders substantive privacy sections including external media and local reader data', async () => {
    const { fixture } = await setup('privacy');
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('Политика конфиденциальности');
    expect(text).toContain('IndexedDB');
    expect(text).toContain('IP-адрес');
    expect(text).toContain('DeliveryId');
  });

  it('links copyright complaint and distinguishes moratorium, LegalHold and DMCA window', async () => {
    const { fixture } = await setup('copyright');
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelector('a[href="/copyright/new"]')).not.toBeNull();
    expect(root.textContent).toContain('48 часов');
    expect(root.textContent).toContain('не истекает вместе с мораторием');
    expect(root.textContent).toContain('не ранее 10 и не позднее 14 рабочих дней');
  });

  it('sets HTTP 404, noindex and useful links for an unknown legal page', async () => {
    const { fixture, responseInit } = await setup('unknown-page?token=secret');
    const root = fixture.nativeElement as HTMLElement;
    expect(responseInit.status).toBe(404);
    expect(root.querySelector('h1')?.textContent).toContain('Страница правил не найдена');
    expect(root.querySelector('a[href="/legal/copyright"]')).not.toBeNull();
    expect(document.head.querySelector('meta[name="robots"]')?.getAttribute('content')).toContain('noindex');
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).not.toContain('token=secret');
  });
});
