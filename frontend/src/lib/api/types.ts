// DTOs mirroring the PlexInk backend (camelCase, enums as strings, nulls omitted → optional).
export type Language = 'En' | 'Es';
export type RequestView = 'Swipe' | 'Inbox' | 'Pipeline';
export type ServiceKind = 'Consultation' | 'TattooSession';
export type BookingMode = 'RequestOnly' | 'ApprovalRequired' | 'Instant';
export type DepositKind = 'None' | 'Fixed' | 'Percent';
export type BlockSource = 'Manual' | 'Ical';
export type AppointmentStatus = 'Pending' | 'Confirmed' | 'Completed' | 'Cancelled' | 'NoShow' | 'Expired';
export type AppointmentSource = 'PublicBooking' | 'Artist' | 'Session';
export type ColorPreference = 'BlackAndGrey' | 'Color' | 'Unsure';
export type TriageStatus = 'New' | 'Saved' | 'Interested' | 'Declined';
export type TriageAction = 'Save' | 'Interested' | 'SuperLike' | 'Decline' | 'Undo';
export type MessageSender = 'Artist' | 'Client';
export type QuoteStatus = 'Draft' | 'Sent' | 'Accepted' | 'Rejected' | 'Superseded' | 'Expired';
export type PaymentMethod = 'ExternalLink' | 'Offline';
export type DepositStatus = 'Recorded' | 'Reconciled' | 'Voided';
export type SessionStatus = 'Planned' | 'Scheduled' | 'Completed' | 'Cancelled';
export type ProjectStatus =
  | 'Quoting'
  | 'AwaitingClient'
  | 'AwaitingDeposit'
  | 'ReadyToSchedule'
  | 'Scheduled'
  | 'Completed'
  | 'Cancelled';
export type ScheduleMode = 'AllOrNothing' | 'Progressive';
export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';
export type ThemeKey = 'ink' | 'paper' | 'bone' | 'neon' | 'crimson' | 'jade' | 'sakura' | 'desert' | 'midnight' | 'brutal';

export type BodyView = 'Front' | 'Back';
/** Placement oval on the body diagram; all values normalized 0–1 (x/y = centre). */
export interface BodyMark {
  view: BodyView;
  x: number;
  y: number;
  width: number;
  height: number;
}

export const THEME_KEYS: ThemeKey[] = ['ink', 'paper', 'bone', 'neon', 'crimson', 'jade', 'sakura', 'desert', 'midnight', 'brutal'];

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
  sessions?: { sessionId: string; error: string }[];
  [key: string]: unknown;
}

// Auth
export interface ArtistSummary {
  id: string;
  slug: string;
  displayName: string;
}
export interface Me {
  id: string;
  email: string;
  preferredLanguage: Language;
  artist?: ArtistSummary;
  createdAt: string;
}
export interface MagicLinkResponse {
  sent: boolean;
  codeLength: number;
  expiresInMinutes: number;
}
export interface VerifyResponse {
  user: Me;
  returnPath?: string;
}

// Artist
export interface ArtistProfile {
  id: string;
  slug: string;
  displayName: string;
  bio?: string;
  instagramHandle?: string;
  country: string;
  currency: string;
  timeZone: string;
  language: Language;
  themeKey: ThemeKey;
  customCssDraft?: string;
  customCssPublished?: string;
  customCssEntitled: boolean;
  preferredRequestView: RequestView;
  declineNotifyDelayMinutes: number;
  approvalHoldHours: number;
  slotStepMinutes: number;
  acceptingRequests: boolean;
}
export type UpdateProfileRequest = Partial<
  Omit<ArtistProfile, 'id' | 'customCssDraft' | 'customCssPublished' | 'customCssEntitled'>
>;
export interface CreateProfileRequest {
  slug: string;
  displayName: string;
  country: string;
  timeZone: string;
  language: Language;
  city?: string;
}
export interface CssResult {
  draft?: string;
  published?: string;
  entitled: boolean;
}
export interface Location {
  id: string;
  name: string;
  address?: string;
  city?: string;
  country: string;
  timeZone: string;
  isActive: boolean;
}
export interface LocationRequest {
  name: string;
  address?: string;
  city?: string;
  country?: string;
  timeZone?: string;
  isActive?: boolean;
}
export interface Rule {
  id?: string;
  locationId: string;
  day: DayOfWeek;
  startTime: string; // HH:mm:ss
  endTime: string;
  validFrom?: string; // YYYY-MM-DD
  validUntil?: string;
  label?: string;
}
export interface Service {
  id: string;
  kind: ServiceKind;
  title: string;
  description?: string;
  durationMinutes: number;
  bufferBeforeMinutes: number;
  bufferAfterMinutes: number;
  minLeadMinutes: number;
  maxHorizonDays: number;
  bookingMode: BookingMode;
  depositKind: DepositKind;
  depositValue: number;
  priceMinor?: number;
  active: boolean;
  sortOrder: number;
}
export type ServiceRequest = Omit<Service, 'id'>;

// Public
export interface PortfolioItem {
  id: string;
  url: string;
  caption?: string;
  sortOrder: number;
}
export interface PublicService {
  id: string;
  kind: ServiceKind;
  title: string;
  description?: string;
  durationMinutes: number;
  bookingMode: BookingMode;
  depositKind: DepositKind;
  depositValue: number;
  priceMinor?: number;
}
export interface PublicLocation {
  id: string;
  name: string;
  city?: string;
  country: string;
  timeZone: string;
}
export interface PublicTrip {
  locationId: string;
  locationName: string;
  city?: string;
  from?: string;
  until?: string;
  label?: string;
}
export interface PublicArtist {
  slug: string;
  displayName: string;
  bio?: string;
  instagramHandle?: string;
  country: string;
  currency: string;
  language: Language;
  themeKey: ThemeKey;
  customCss?: string;
  acceptingRequests: boolean;
  portfolio: PortfolioItem[];
  services: PublicService[];
  locations: PublicLocation[];
  trips: PublicTrip[];
}
export interface Slot {
  locationId: string;
  locationName: string;
  city: string;
  date: string;
  startsAt: string;
  endsAt: string;
  timeZone: string;
}
export interface PublicBookingRequest {
  serviceId: string;
  locationId: string;
  startsAt: string;
  name: string;
  email: string;
  phone?: string;
  notes?: string;
  language: Language;
  consent: boolean;
  idempotencyKey: string;
}
export interface PublicBookingResult {
  appointmentId: string;
  status: AppointmentStatus;
  startsAt: string;
  endsAt: string;
  timeZone: string;
  portalToken: string;
}
export interface IntakeRequest {
  name: string;
  email: string;
  phone?: string;
  idea: string;
  placement: string;
  mark?: BodyMark;
  size: string;
  style?: string;
  color?: ColorPreference;
  isCoverUp: boolean;
  budgetMinor?: number;
  dateFlexibility?: string;
  preferredDates?: string;
  language: Language;
  consent: boolean;
  idempotencyKey: string;
}
export interface IntakeResult {
  requestId: string;
  portalToken: string;
}

// Calendar
export interface Appointment {
  id: string;
  status: AppointmentStatus;
  source: AppointmentSource;
  startsAt: string;
  endsAt: string;
  occupiedFrom: string;
  occupiedUntil: string;
  timeZone: string;
  locationId: string;
  serviceId?: string;
  serviceTitle?: string;
  projectId?: string;
  sessionId?: string;
  clientContactId?: string;
  clientName?: string;
  clientEmail?: string;
  notes?: string;
  holdExpiresAt?: string;
  cancelReason?: string;
}
export interface Block {
  id: string;
  startsAt: string;
  endsAt: string;
  allDay: boolean;
  title?: string;
  source: BlockSource;
  icalFeedId?: string;
}
export interface BlockRequest {
  startsAt?: string;
  endsAt?: string;
  startDate?: string;
  endDate?: string;
  allDay: boolean;
  title?: string;
}
export interface BlockResult {
  block: Block;
  conflictingAppointmentIds: string[];
}
export interface Agenda {
  appointments: Appointment[];
  blocks: Block[];
  conflictingAppointmentIds: string[];
}
export interface ArtistBookingRequest {
  locationId: string;
  startsAt: string;
  durationMinutes: number;
  serviceId?: string;
  clientName?: string;
  clientEmail?: string;
  notes?: string;
  notifyClient: boolean;
}
export interface IcalFeed {
  id: string;
  name: string;
  hasUrl: boolean;
  urlHint?: string;
  lastEventCount: number;
  lastImportedAt?: string;
  lastError?: string;
}
export interface ImportResult {
  feed: IcalFeed;
  imported: number;
  conflictingAppointmentIds: string[];
}

// Requests
export interface RequestCard {
  id: string;
  clientName: string;
  idea: string;
  placement: string;
  mark?: BodyMark;
  size: string;
  style: string;
  color: ColorPreference;
  isCoverUp: boolean;
  budgetMinor?: number;
  budgetCurrency?: string;
  preferredDates?: string;
  triageStatus: TriageStatus;
  stage: string;
  isRead: boolean;
  projectId?: string;
  imageUrls: string[];
  createdAt: string;
  lastActivityAt: string;
  version: number;
}
export interface Message {
  id: string;
  sender: MessageSender;
  body: string;
  createdAt: string;
}
export interface RequestActionItem {
  id: string;
  action: TriageAction;
  previousStatus: TriageStatus;
  newStatus: TriageStatus;
  createdAt: string;
  undoneAt?: string;
  canUndo: boolean;
}
export interface RequestDetail {
  request: RequestCard;
  clientEmail: string;
  clientPhone?: string;
  language: Language;
  dateFlexibility?: string;
  messages: Message[];
  actions: RequestActionItem[];
}
export interface TriageResult {
  request: RequestCard;
  actionId: string;
  undoable: boolean;
}

// Projects
export interface Quote {
  id: string;
  number: number;
  status: QuoteStatus;
  totalMinor: number;
  currency: string;
  depositKind: DepositKind;
  depositValue: number;
  depositMinor: number;
  estimatedSessions?: number;
  notes?: string;
  terms?: string;
  expiresAt?: string;
  sentAt?: string;
  decidedAt?: string;
  version: number;
}
export interface QuoteDraftRequest {
  totalMinor: number;
  depositKind: DepositKind;
  depositValue: number;
  estimatedSessions?: number;
  notes?: string;
  terms?: string;
  validDays?: number;
}
export interface Deposit {
  id: string;
  quoteRevisionId: string;
  amountMinor: number;
  currency: string;
  method: PaymentMethod;
  reference?: string;
  payeeName: string;
  status: DepositStatus;
  reconciledAt?: string;
  createdAt: string;
}
export interface DepositRequest {
  amountMinor: number;
  method: PaymentMethod;
  reference?: string;
  reconciled: boolean;
}
export interface Session {
  id: string;
  number: number;
  durationMinutes: number;
  locationId?: string;
  notes?: string;
  status: SessionStatus;
  appointmentId?: string;
  startsAt?: string;
  timeZone?: string;
  version: number;
}
export interface SessionRequest {
  durationMinutes: number;
  locationId?: string;
  notes?: string;
}
export interface Project {
  id: string;
  requestId: string;
  clientName: string;
  clientEmail: string;
  idea: string;
  currency: string;
  status: ProjectStatus;
  depositRequiredMinor: number;
  depositReconciledMinor: number;
  depositSatisfied: boolean;
  quotes: Quote[];
  deposits: Deposit[];
  sessions: Session[];
  cancelledAt?: string;
  version: number;
}
export interface ScheduleItem {
  sessionId: string;
  startsAt: string;
  locationId?: string;
}
export interface ScheduleItemResult {
  sessionId: string;
  appointmentId?: string;
  error?: string;
}
export interface ScheduleResult {
  items: ScheduleItemResult[];
  project: Project;
}

// Client portal
export interface PortalQuote {
  id: string;
  number: number;
  status: QuoteStatus;
  totalMinor: number;
  currency: string;
  depositMinor: number;
  estimatedSessions?: number;
  notes?: string;
  terms?: string;
  expiresAt?: string;
  sentAt?: string;
}
export interface PortalSession {
  number: number;
  durationMinutes: number;
  status: SessionStatus;
  startsAt?: string;
  timeZone?: string;
}
export interface PortalRequest {
  id: string;
  idea: string;
  placement: string;
  mark?: BodyMark;
  size: string;
  status: string;
  createdAt: string;
  imageUrls: string[];
  messages: Message[];
  projectStatus?: ProjectStatus;
  depositRequiredMinor: number;
  depositReceivedMinor: number;
  quotes: PortalQuote[];
  sessions: PortalSession[];
}
export interface PortalAppointment {
  id: string;
  status: AppointmentStatus;
  startsAt: string;
  endsAt: string;
  timeZone: string;
  locationName: string;
  locationAddress?: string;
  locationCity?: string;
  serviceTitle?: string;
  holdExpiresAt?: string;
  canCancel: boolean;
}
export interface PortalView {
  artistName: string;
  artistSlug: string;
  clientName: string;
  language: Language;
  requests: PortalRequest[];
  appointments: PortalAppointment[];
}
