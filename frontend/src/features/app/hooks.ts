import { useQuery } from '@tanstack/react-query';
import { api } from '@/lib/api/api';

export const keys = {
  profile: ['artist', 'profile'] as const,
  locations: ['artist', 'locations'] as const,
  rules: ['artist', 'rules'] as const,
  services: ['artist', 'services'] as const,
  agenda: (from: string, to: string) => ['artist', 'agenda', from, to] as const,
  agendaAll: ['artist', 'agenda'] as const,
  slots: ['artist', 'slots'] as const,
  ical: ['artist', 'ical'] as const,
  portfolio: ['artist', 'portfolio'] as const,
  requests: (includeDeclined: boolean) => ['artist', 'requests', includeDeclined] as const,
  requestsAll: ['artist', 'requests'] as const,
  request: (id: string) => ['artist', 'request', id] as const,
  project: (id: string) => ['artist', 'project', id] as const,
};

export const useProfile = () => useQuery({ queryKey: keys.profile, queryFn: api.profile, staleTime: 60_000 });
export const useLocations = () => useQuery({ queryKey: keys.locations, queryFn: api.locations, staleTime: 60_000 });
export const useServices = () => useQuery({ queryKey: keys.services, queryFn: api.services, staleTime: 60_000 });
