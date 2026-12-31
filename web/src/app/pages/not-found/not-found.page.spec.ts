import { RESPONSE_INIT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { setHttpStatus } from '../../core/http-status';
import { NotFoundPageComponent } from './not-found.page';

describe('NotFoundPageComponent and setHttpStatus', () => {
  it('is a safe no-op when RESPONSE_INIT is unavailable', () => {
    expect(TestBed.runInInjectionContext(() => setHttpStatus(404))).toBe(false);
  });

  it('sets HTTP status 404 on SSR response init when component is created', async () => {
    const responseInit = { status: 200 };
    await TestBed.configureTestingModule({
      imports: [NotFoundPageComponent],
      providers: [
        provideRouter([]),
        { provide: RESPONSE_INIT, useValue: responseInit },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(NotFoundPageComponent);
    fixture.detectChanges();

    expect(responseInit.status).toBe(404);
    expect(fixture.nativeElement.querySelector('h1')?.textContent).toContain('не найдена');
  });
});
