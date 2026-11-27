import { TestBed } from '@angular/core/testing';
import { TranslocoService } from '@jsverse/transloco';
import { translocoTesting } from '../../../testing/transloco-testing';
import { describeError, describeErrorKey } from './error-message';

describe('describeError', () => {
  let transloco: TranslocoService;

  beforeEach(() => {
    TestBed.configureTestingModule({ imports: [translocoTesting()] });
    transloco = TestBed.inject(TranslocoService);
  });

  it('uses the translated message of a known code without a reference', () => {
    expect(describeError(transloco, 409, 'application.already_submitted', 'c-1')).toEqual({
      message: expect.stringContaining('already applied'),
    });
  });

  it('falls back to the generic message with the reference for an unknown code', () => {
    expect(describeError(transloco, 422, 'some.unknown_code', 'c-2')).toEqual({
      message: 'Something went wrong',
      correlationId: 'c-2',
    });
  });

  it.each([500, 503, 0])('falls back to the generic message for status %i', (status) => {
    expect(describeError(transloco, status, 'unexpected_error', 'c-3')).toEqual({
      message: 'Something went wrong',
      correlationId: 'c-3',
    });
  });

  it('falls back to the generic message when there is no code', () => {
    expect(describeError(transloco, 400, undefined, undefined)).toEqual({
      message: 'Something went wrong',
      correlationId: undefined,
    });
  });

  it('describes a known code as its translation key so the text can follow the language', () => {
    expect(describeErrorKey(transloco, 409, 'application.already_submitted', 'c-1')).toEqual({
      key: 'errors.application.already_submitted',
    });
  });

  it('describes an unknown code, a 5xx and a network error as the generic key with the reference', () => {
    expect(describeErrorKey(transloco, 422, 'some.unknown_code', 'c-2')).toEqual({
      key: 'errors.unexpected_error',
      correlationId: 'c-2',
    });
    expect(describeErrorKey(transloco, 503, 'unexpected_error', 'c-3')).toEqual({
      key: 'errors.unexpected_error',
      correlationId: 'c-3',
    });
    expect(describeErrorKey(transloco, 0, undefined, 'c-4')).toEqual({
      key: 'errors.unexpected_error',
      correlationId: 'c-4',
    });
  });
});
