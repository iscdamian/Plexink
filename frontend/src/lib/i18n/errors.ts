import { ApiError, NetworkError } from '@/lib/api/client';
import type { Dict } from './en';

/** A user-facing message for any thrown error, localized by error code with the server detail as fallback. */
export function errorMessage(error: unknown, t: Dict): string {
  if (error instanceof NetworkError) return t.errors.network;
  if (!(error instanceof ApiError)) return t.errors.generic;
  switch (error.code) {
    case 'rate_limited':
      return t.errors.rateLimited;
    case 'stale_version':
      return t.errors.stale;
    case 'slot_unavailable':
      return error.problem.sessions ? (error.detail ?? t.errors.slotUnavailable) : t.errors.slotUnavailable;
    case 'unauthenticated':
      return t.errors.unauthenticated;
    case 'invalid_or_expired_token':
      return t.errors.invalidToken;
    case 'too_many_attempts':
      return t.errors.tooManyAttempts;
    case 'deposit_required':
      return error.detail ?? t.errors.depositRequired;
    case 'dev_sign_in_disabled':
      return t.errors.devSignInDisabled;
    case 'validation_failed': {
      const first = error.errors ? Object.values(error.errors)[0]?.[0] : undefined;
      return first ?? error.detail ?? t.errors.fixFields;
    }
    case 'not_found':
      return error.title || t.errors.notFound;
    default:
      return error.detail ?? error.title ?? t.errors.generic;
  }
}

/** First validation message for a field (matches "field" and nested keys like "rules[0].endTime"). */
export function fieldError(error: unknown, field: string): string | undefined {
  if (!(error instanceof ApiError) || !error.errors) return undefined;
  const lower = field.toLowerCase();
  const key = Object.keys(error.errors).find((k) => k.toLowerCase() === lower);
  return key ? error.errors[key]?.[0] : undefined;
}
