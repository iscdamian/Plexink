import { useQuery } from '@tanstack/react-query';
import { api } from '@/lib/api/api';
import { ApiError } from '@/lib/api/client';
import type { Me } from '@/lib/api/types';

export const ME_KEY = ['me'] as const;

async function fetchMe(): Promise<Me | null> {
  try {
    return await api.me();
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) return null;
    throw error;
  }
}

export function useMe() {
  return useQuery({ queryKey: ME_KEY, queryFn: fetchMe, staleTime: 5 * 60_000 });
}

/** Only allow same-origin relative paths as post-sign-in destinations. */
export function safeReturnPath(path: string | null | undefined): string {
  if (!path || !path.startsWith('/') || path.startsWith('//') || path.startsWith('/\\')) return '/app/agenda';
  return path;
}
