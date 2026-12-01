import { apiFetch } from './client';
import type * as T from './types';

const enc = encodeURIComponent;

export const api = {
  // Auth
  me: () => apiFetch<T.Me>('/auth/me'),
  magicLink: (body: { email: string; language: T.Language; returnPath?: string }) =>
    apiFetch<T.MagicLinkResponse>('/auth/magic-link', { method: 'POST', body }),
  verify: (body: { token?: string; email?: string; code?: string }) =>
    apiFetch<T.VerifyResponse>('/auth/verify', { method: 'POST', body }),
  devSignIn: (body: { email: string; language: T.Language }) =>
    apiFetch<T.VerifyResponse>('/auth/dev-sign-in', { method: 'POST', body }),
  logout: () => apiFetch<void>('/auth/logout', { method: 'POST' }),

  // Public
  publicArtist: (slug: string) => apiFetch<T.PublicArtist>(`/public/artists/${enc(slug)}`),
  publicSlots: (slug: string, q: { service: string; location?: string; from: string; to: string }) =>
    apiFetch<T.Slot[]>(`/public/artists/${enc(slug)}/slots`, { query: q }),
  book: (slug: string, body: T.PublicBookingRequest) =>
    apiFetch<T.PublicBookingResult>(`/public/artists/${enc(slug)}/bookings`, { method: 'POST', body }),
  submitRequest: (slug: string, data: T.IntakeRequest, images: Blob[]) => {
    const form = new FormData();
    form.append('data', JSON.stringify(data));
    images.forEach((img, i) => form.append('images', img, `reference-${i + 1}.jpg`));
    return apiFetch<T.IntakeResult>(`/public/artists/${enc(slug)}/requests`, { method: 'POST', form });
  },

  // Client portal
  portal: (token: string) => apiFetch<T.PortalView>(`/client/${enc(token)}/`),
  portalMessage: (token: string, requestId: string, body: string) =>
    apiFetch<T.Message>(`/client/${enc(token)}/requests/${requestId}/messages`, { method: 'POST', body: { body } }),
  portalQuote: (token: string, quoteId: string, accept: boolean) =>
    apiFetch<T.Quote>(`/client/${enc(token)}/quotes/${quoteId}/${accept ? 'accept' : 'reject'}`, { method: 'POST' }),
  portalCancel: (token: string, appointmentId: string, reason?: string) =>
    apiFetch<void>(`/client/${enc(token)}/appointments/${appointmentId}/cancel`, { method: 'POST', body: { reason } }),

  // Artist profile & look
  createProfile: (body: T.CreateProfileRequest) => apiFetch<T.ArtistProfile>('/artist/profile', { method: 'POST', body }),
  profile: () => apiFetch<T.ArtistProfile>('/artist/profile'),
  updateProfile: (body: T.UpdateProfileRequest) => apiFetch<T.ArtistProfile>('/artist/profile', { method: 'PUT', body }),
  saveCssDraft: (css: string) => apiFetch<T.CssResult>('/artist/css/draft', { method: 'PUT', body: { css } }),
  publishCss: () => apiFetch<T.CssResult>('/artist/css/publish', { method: 'POST' }),

  // Locations, hours, services
  locations: () => apiFetch<T.Location[]>('/artist/locations'),
  saveLocation: (id: string | null, body: T.LocationRequest) =>
    id ? apiFetch<T.Location>(`/artist/locations/${id}`, { method: 'PUT', body }) : apiFetch<T.Location>('/artist/locations', { method: 'POST', body }),
  deleteLocation: (id: string) => apiFetch<void>(`/artist/locations/${id}`, { method: 'DELETE' }),
  rules: () => apiFetch<T.Rule[]>('/artist/availability'),
  replaceRules: (rules: T.Rule[]) => apiFetch<T.Rule[]>('/artist/availability', { method: 'PUT', body: rules }),
  services: () => apiFetch<T.Service[]>('/artist/services'),
  saveService: (id: string | null, body: T.ServiceRequest) =>
    id ? apiFetch<T.Service>(`/artist/services/${id}`, { method: 'PUT', body }) : apiFetch<T.Service>('/artist/services', { method: 'POST', body }),
  deleteService: (id: string) => apiFetch<void>(`/artist/services/${id}`, { method: 'DELETE' }),

  // Agenda
  agenda: (from: string, to: string) => apiFetch<T.Agenda>('/artist/agenda', { query: { from, to } }),
  artistSlots: (q: { service: string; location?: string; from: string; to: string }) => apiFetch<T.Slot[]>('/artist/slots', { query: q }),
  createBlock: (body: T.BlockRequest) => apiFetch<T.BlockResult>('/artist/blocks', { method: 'POST', body }),
  deleteBlock: (id: string) => apiFetch<void>(`/artist/blocks/${id}`, { method: 'DELETE' }),
  createAppointment: (body: T.ArtistBookingRequest) => apiFetch<T.Appointment>('/artist/appointments', { method: 'POST', body }),
  confirmAppointment: (id: string) => apiFetch<T.Appointment>(`/artist/appointments/${id}/confirm`, { method: 'POST' }),
  cancelAppointment: (id: string, body: { reason?: string; notifyClient: boolean }) =>
    apiFetch<T.Appointment>(`/artist/appointments/${id}/cancel`, { method: 'POST', body }),
  rescheduleAppointment: (id: string, body: { startsAt: string; durationMinutes?: number; locationId?: string; notifyClient: boolean }) =>
    apiFetch<T.Appointment>(`/artist/appointments/${id}/reschedule`, { method: 'POST', body }),
  completeAppointment: (id: string) => apiFetch<T.Appointment>(`/artist/appointments/${id}/complete`, { method: 'POST' }),
  noShowAppointment: (id: string) => apiFetch<T.Appointment>(`/artist/appointments/${id}/no-show`, { method: 'POST' }),

  // iCal
  icalFeeds: () => apiFetch<T.IcalFeed[]>('/artist/ical'),
  addIcalUrl: (body: { name?: string; url: string }) => apiFetch<T.ImportResult>('/artist/ical', { method: 'POST', body }),
  importIcalFile: (file: File, name?: string) => {
    const form = new FormData();
    form.append('file', file);
    if (name) form.append('name', name);
    return apiFetch<T.ImportResult>('/artist/ical/import', { method: 'POST', form });
  },
  refreshIcal: (id: string) => apiFetch<T.ImportResult>(`/artist/ical/${id}/refresh`, { method: 'POST' }),
  deleteIcal: (id: string) => apiFetch<void>(`/artist/ical/${id}`, { method: 'DELETE' }),

  // Portfolio
  portfolio: () => apiFetch<T.PortfolioItem[]>('/artist/portfolio'),
  uploadPortfolio: (image: Blob, caption?: string) => {
    const form = new FormData();
    form.append('image', image, 'portfolio.jpg');
    if (caption) form.append('caption', caption);
    return apiFetch<T.PortfolioItem>('/artist/portfolio', { method: 'POST', form });
  },
  updatePortfolio: (id: string, body: { caption?: string; sortOrder: number }) =>
    apiFetch<void>(`/artist/portfolio/${id}`, { method: 'PUT', body }),
  deletePortfolio: (id: string) => apiFetch<void>(`/artist/portfolio/${id}`, { method: 'DELETE' }),

  // Requests
  requests: (includeDeclined = false) => apiFetch<T.RequestCard[]>('/artist/requests', { query: { includeDeclined } }),
  request: (id: string) => apiFetch<T.RequestDetail>(`/artist/requests/${id}`),
  triage: (id: string, body: { action: T.TriageAction; idempotencyKey: string; expectedVersion?: number }) =>
    apiFetch<T.TriageResult>(`/artist/requests/${id}/triage`, { method: 'POST', body }),
  undo: (id: string) => apiFetch<T.RequestCard>(`/artist/requests/${id}/undo`, { method: 'POST' }),
  artistMessage: (id: string, body: string) => apiFetch<T.Message>(`/artist/requests/${id}/messages`, { method: 'POST', body: { body } }),
  openProject: (requestId: string) => apiFetch<T.Project>(`/artist/requests/${requestId}/project`, { method: 'POST' }),

  // Projects
  project: (id: string) => apiFetch<T.Project>(`/artist/projects/${id}/`),
  saveQuote: (id: string, body: T.QuoteDraftRequest) => apiFetch<T.Project>(`/artist/projects/${id}/quote`, { method: 'PUT', body }),
  sendQuote: (id: string) => apiFetch<T.Project>(`/artist/projects/${id}/quote/send`, { method: 'POST' }),
  recordDeposit: (id: string, body: T.DepositRequest) => apiFetch<T.Project>(`/artist/projects/${id}/deposits`, { method: 'POST', body }),
  reconcileDeposit: (id: string, depositId: string) =>
    apiFetch<T.Project>(`/artist/projects/${id}/deposits/${depositId}/reconcile`, { method: 'POST' }),
  voidDeposit: (id: string, depositId: string) => apiFetch<T.Project>(`/artist/projects/${id}/deposits/${depositId}/void`, { method: 'POST' }),
  addSession: (id: string, body: T.SessionRequest) => apiFetch<T.Project>(`/artist/projects/${id}/sessions`, { method: 'POST', body }),
  updateSession: (id: string, sessionId: string, body: T.SessionRequest) =>
    apiFetch<T.Project>(`/artist/projects/${id}/sessions/${sessionId}`, { method: 'PUT', body }),
  deleteSession: (id: string, sessionId: string) => apiFetch<T.Project>(`/artist/projects/${id}/sessions/${sessionId}`, { method: 'DELETE' }),
  schedule: (id: string, body: { items: T.ScheduleItem[]; mode: T.ScheduleMode; notifyClient: boolean }) =>
    apiFetch<T.ScheduleResult>(`/artist/projects/${id}/schedule`, { method: 'POST', body }),
  cancelProject: (id: string, notifyClient: boolean) => apiFetch<T.Project>(`/artist/projects/${id}/cancel`, { method: 'POST', body: { notifyClient } }),
};
