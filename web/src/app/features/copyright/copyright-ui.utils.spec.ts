import {
  caseStatusLabel,
  counterNoticeStatusLabel,
  extractCaseToken,
  isSafeHttpUrl,
  resolutionLabel,
  suggestedStepLabel,
  targetActionLabel,
} from './copyright-ui.utils';

describe('copyright UI utilities', () => {
  it('labels every case status in Russian without undefined', () => {
    for (const status of ['received', 'verificationPending', 'needsInformation', 'inReview', 'awaitingParty', 'closed']) {
      expect(caseStatusLabel(status)).toBeTruthy();
      expect(caseStatusLabel(status)).not.toBe('undefined');
    }
  });

  it('labels every resolution without mixing process and result', () => {
    for (const status of ['none', 'rejected', 'accessDisabled', 'withdrawn', 'reinstated', 'courtOrderedHold', 'otherLegalAction']) {
      expect(resolutionLabel(status)).toBeTruthy();
    }
    expect(resolutionLabel('none')).toContain('ещё не принято');
  });

  it('labels every target action and counter notice status', () => {
    for (const status of ['none', 'temporarilyDisabled', 'disabled', 'reinstated']) {
      expect(targetActionLabel(status)).toBeTruthy();
    }
    for (const status of ['submitted', 'needsInformation', 'forwarded', 'reinstatementScheduled', 'courtActionReported', 'completed', 'rejected']) {
      expect(counterNoticeStatusLabel(status)).toBeTruthy();
    }
  });

  it('accepts only HTTP evidence links', () => {
    expect(isSafeHttpUrl('https://example.org/proof')).toBe(true);
    expect(isSafeHttpUrl('http://example.org/proof')).toBe(true);
    expect(isSafeHttpUrl('javascript:alert(1)')).toBe(false);
    expect(isSafeHttpUrl('data:text/html,hello')).toBe(false);
    expect(isSafeHttpUrl('file:///tmp/proof')).toBe(false);
  });

  it('extracts a token from a pasted private link and trims plain input', () => {
    expect(extractCaseToken('https://site/copyright/case/CR-1?accessToken=abc123')).toBe('abc123');
    expect(extractCaseToken('  plain-token  ')).toBe('plain-token');
  });

  it('provides human-only repeat assessment recommendations', () => {
    for (const step of ['none', 'warning', 'premoderation', 'temporaryRestrictionReview', 'humanTerminationReview']) {
      expect(suggestedStepLabel(step)).toBeTruthy();
    }
  });
});
