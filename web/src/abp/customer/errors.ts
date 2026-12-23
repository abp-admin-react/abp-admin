import catalogJson from './public-error-catalog.json';

export type CustomerErrorKind =
  | 'business'
  | 'validation'
  | 'authentication'
  | 'forbidden'
  | 'notFound'
  | 'rateLimited'
  | 'conflict'
  | 'server'
  | 'network'
  | 'timeout'
  | 'cancelled'
  | 'outcomeUnknown';

export type CustomerError = Error & {
  code?: string;
  kind: CustomerErrorKind;
  httpStatus?: number;
  fieldErrors: Record<string, string[]>;
  correlationId?: string;
  retryAfterSeconds?: number;
};

export type CustomerErrorDisplay = 'global' | 'page' | 'form' | 'none';

export interface AbpRemoteServiceErrorResponse {
  error: {
    code?: string | null;
    message?: string | null;
    details?: string | null;
    data?: Record<string, unknown> | null;
    validationErrors?: Array<{
      message?: string | null;
      members?: string[] | null;
    }> | null;
  };
}

export interface OAuthErrorResponse {
  error?: string | null;
  error_description?: string | null;
}

export interface PublicErrorCatalogEntry {
  code: string;
  kind: CustomerErrorKind;
  dataFields: string[];
  httpStatuses: number[];
}

export interface PublicErrorCatalogSnapshot {
  schemaVersion: number;
  entries: PublicErrorCatalogEntry[];
}

export const PUBLIC_ERROR_CONTRACT_SCHEMA_VERSION = 1;

export const publicErrorCatalog: PublicErrorCatalogSnapshot =
  catalogJson as PublicErrorCatalogSnapshot;

export const CustomerErrorLimits = {
  maxPublicMessageLength: 1000,
  maxValidationErrors: 20,
  maxPublicParameterLength: 256,
} as const;

export interface ClientFailureResult {
  code: string;
  message: string;
  correlationId: string | null;
  data: Record<string, unknown>;
}

export type CustomerLocalMessages = {
  authentication: string;
  forbidden: string;
  validation: string;
  notFound: string;
  rateLimited: string;
  conflict: string;
  business: string;
  server: string;
  network: string;
  timeout: string;
  cancelled: string;
  outcomeUnknown: string;
};

export type CreateCustomerErrorInput = {
  message: string;
  kind: CustomerErrorKind;
  code?: string;
  httpStatus?: number;
  fieldErrors?: Record<string, string[]>;
  correlationId?: string;
  retryAfterSeconds?: number;
};

export type ParsedAbpError = {
  code?: string;
  message?: string;
  data: Record<string, unknown>;
  validationErrors: Array<{ message?: string; members: string[] }>;
};

export type ParsedOAuthError = {
  error?: string;
  errorDescription?: string;
};

export type NormalizeCustomerErrorInput = {
  status?: number;
  body?: unknown;
  headers?: Record<string, string> | Headers;
  catalog: PublicErrorCatalogSnapshot;
  localMessages: CustomerLocalMessages;
  method?: string;
  aborted?: boolean;
  timeout?: boolean;
  network?: boolean;
  redirectFailed?: boolean;
  asResultItem?: boolean;
  now?: number;
};

const CUSTOMER_ERROR_NAME = 'CustomerError';
const MAX_RETRY_AFTER_COUNTDOWN_SECONDS = 86400;

const INTERNAL_KEYS = new Set([
  'stack',
  'stackTrace',
  'stackTraceString',
  'exception',
  'exceptionType',
  'innerException',
  'inner',
  'cause',
  'raw',
  'config',
  'response',
  'token',
  'accessToken',
  'refreshToken',
  'password',
  'connectionString',
  'sql',
  'filePath',
  'lineNumber',
  'entityType',
  'entityId',
  'traceIdentifier',
  'targetSite',
  'source',
  'className',
]);

const AUTHENTICATION_CODE = 'Client:AuthenticationRequired';

export function isRecord(value: unknown): value is Record<string, unknown> {
  return value !== null && typeof value === 'object' && !Array.isArray(value);
}

function hasInternalKeys(value: Record<string, unknown>): boolean {
  return Object.keys(value).some((key) => INTERNAL_KEYS.has(key));
}

function isHtmlPayload(body: string): boolean {
  const head = body.trim().slice(0, 512).toLowerCase();
  return (
    head.startsWith('<!doctype') ||
    head.startsWith('<head') ||
    head.includes('<html') ||
    head.includes('<body')
  );
}

function isSafePublicMessage(message: string): boolean {
  if (!message || message.length > CustomerErrorLimits.maxPublicMessageLength) {
    return false;
  }
  if (/<[a-z!?/]/i.test(message)) {
    return false;
  }
  if (message.includes('\u0000')) {
    return false;
  }
  return true;
}

function catalogEntries(
  catalog: PublicErrorCatalogSnapshot,
): PublicErrorCatalogEntry[] {
  if (catalog.schemaVersion !== PUBLIC_ERROR_CONTRACT_SCHEMA_VERSION) {
    return [];
  }
  return Array.isArray(catalog.entries) ? catalog.entries : [];
}

function findCatalogEntry(
  catalog: PublicErrorCatalogSnapshot,
  code: string | undefined,
): PublicErrorCatalogEntry | undefined {
  if (!code) {
    return undefined;
  }
  return catalogEntries(catalog).find((entry) => entry.code === code);
}

function allowedDataFields(
  catalog: PublicErrorCatalogSnapshot,
  code: string | undefined,
): Set<string> {
  const entry = findCatalogEntry(catalog, code);
  if (entry) {
    return new Set(entry.dataFields);
  }
  return new Set(['correlationId']);
}

function isNonNegativeInt(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= 0;
}

function parseNonNegativeIntToken(raw: string): number | undefined {
  const trimmed = raw.trim();
  if (!/^\d+$/.test(trimmed)) {
    return undefined;
  }
  const parsed = Number(trimmed);
  if (!Number.isSafeInteger(parsed) || parsed < 0) {
    return undefined;
  }
  return parsed;
}

function readHeader(
  headers: Record<string, string> | Headers | undefined,
  name: string,
): string | undefined {
  if (!headers) {
    return undefined;
  }
  if (typeof (headers as Headers).get === 'function') {
    const value = (headers as Headers).get(name);
    return value == null || value === '' ? undefined : value;
  }
  const needle = name.toLowerCase();
  for (const [key, value] of Object.entries(
    headers as Record<string, string>,
  )) {
    if (key.toLowerCase() === needle && value !== '') {
      return value;
    }
  }
  return undefined;
}

function parseRetryAfterHeader(raw: string, now: number): number | undefined {
  const asInt = parseNonNegativeIntToken(raw);
  if (asInt !== undefined) {
    return asInt;
  }
  if (!/[A-Za-z]/.test(raw)) {
    return undefined;
  }
  const parsedDate = Date.parse(raw);
  if (Number.isNaN(parsedDate)) {
    return undefined;
  }
  const deltaSeconds = Math.ceil((parsedDate - now) / 1000);
  return deltaSeconds < 0 ? 0 : deltaSeconds;
}

function countdownSeconds(value: number | undefined): number | undefined {
  if (value === undefined || value < 0) {
    return undefined;
  }
  if (value > MAX_RETRY_AFTER_COUNTDOWN_SECONDS) {
    return undefined;
  }
  return value;
}

function resolveRetryAfterSeconds(input: {
  headerValue?: string;
  bodyValue?: unknown;
  now: number;
}): number | undefined {
  const fromHeader =
    input.headerValue === undefined
      ? undefined
      : parseRetryAfterHeader(input.headerValue, input.now);
  if (fromHeader !== undefined) {
    return countdownSeconds(fromHeader);
  }
  if (isNonNegativeInt(input.bodyValue)) {
    return countdownSeconds(input.bodyValue);
  }
  if (typeof input.bodyValue === 'string') {
    const parsed = parseNonNegativeIntToken(input.bodyValue);
    return countdownSeconds(parsed);
  }
  return undefined;
}

function parseErrorBody(body: unknown): Record<string, unknown> | null {
  if (typeof body === 'string') {
    if (isHtmlPayload(body)) return null;
    const trimmed = body.trim();
    if (!trimmed.startsWith('{')) return null;
    try {
      body = JSON.parse(trimmed);
    } catch {
      return null;
    }
  }
  return isRecord(body) && !hasInternalKeys(body) ? body : null;
}

function parseDataObject(
  data: unknown,
  allowed: Set<string>,
): Record<string, unknown> | null {
  if (data == null) {
    return {};
  }
  if (!isRecord(data) || hasInternalKeys(data)) {
    return null;
  }
  const result: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(data)) {
    if (!allowed.has(key)) {
      return null;
    }
    if (key === 'correlationId') {
      if (value == null) {
        continue;
      }
      if (
        typeof value !== 'string' ||
        value.length > CustomerErrorLimits.maxPublicParameterLength
      ) {
        return null;
      }
      result[key] = value;
      continue;
    }
    if (key === 'retryAfterSeconds') {
      if (value == null) {
        continue;
      }
      if (isNonNegativeInt(value)) {
        result[key] = value;
        continue;
      }
      if (typeof value === 'string') {
        const parsed = parseNonNegativeIntToken(value);
        if (parsed !== undefined) {
          result[key] = parsed;
        }
      }
      continue;
    }
    result[key] = value;
  }
  return result;
}

function parseValidationErrors(
  value: unknown,
): Array<{ message?: string; members: string[] }> | null {
  if (value == null) {
    return [];
  }
  if (!Array.isArray(value)) {
    return null;
  }
  const items: Array<{ message?: string; members: string[] }> = [];
  for (const entry of value.slice(0, CustomerErrorLimits.maxValidationErrors)) {
    if (!isRecord(entry) || hasInternalKeys(entry)) {
      return null;
    }
    const membersRaw = entry.members;
    if (membersRaw != null && !Array.isArray(membersRaw)) {
      return null;
    }
    const members = Array.isArray(membersRaw)
      ? membersRaw.filter(
          (member): member is string =>
            typeof member === 'string' &&
            member.length > 0 &&
            member.length <= CustomerErrorLimits.maxPublicParameterLength,
        )
      : [];
    const message =
      typeof entry.message === 'string' && isSafePublicMessage(entry.message)
        ? entry.message
        : undefined;
    items.push({ message, members });
  }
  return items;
}

function toFieldErrors(
  validationErrors: Array<{ message?: string; members: string[] }>,
): Record<string, string[]> {
  const fieldErrors: Record<string, string[]> = Object.create(null);
  for (const item of validationErrors) {
    if (!item.message || item.members.length === 0) {
      continue;
    }
    for (const member of item.members) {
      if (!fieldErrors[member]) {
        fieldErrors[member] = [];
      }
      if (!fieldErrors[member].includes(item.message)) {
        fieldErrors[member].push(item.message);
      }
    }
  }
  return fieldErrors;
}

function kindFromHttpStatus(
  status: number,
  fieldErrors: Record<string, string[]>,
): CustomerErrorKind {
  if (status === 401) {
    return 'authentication';
  }
  if (status === 403) {
    return 'forbidden';
  }
  if (status === 404) {
    return 'notFound';
  }
  if (status === 409) {
    return 'conflict';
  }
  if (status === 429) {
    return 'rateLimited';
  }
  if (status === 400) {
    return Object.keys(fieldErrors).length > 0 ? 'validation' : 'business';
  }
  if (status >= 500) {
    return 'server';
  }
  if (status >= 400) {
    return 'business';
  }
  return 'server';
}

function kindFromOAuthError(
  error: string | undefined,
  status?: number,
): CustomerErrorKind | undefined {
  if (!error) {
    return undefined;
  }
  if (error === 'access_denied') {
    return status === 403 ? 'forbidden' : 'authentication';
  }
  if (
    error === 'invalid_token' ||
    error === 'invalid_grant' ||
    error === 'unauthorized_client' ||
    error === 'login_required' ||
    error === 'session_revoked'
  ) {
    return 'authentication';
  }
  if (error === 'slow_down') {
    return 'rateLimited';
  }
  if (error === 'server_error' || error === 'temporarily_unavailable') {
    return 'server';
  }
  return undefined;
}

function isAllowedCombination(
  entry: PublicErrorCatalogEntry,
  status: number | undefined,
): boolean {
  if (status === undefined || !entry.httpStatuses.includes(status)) {
    return false;
  }
  switch (entry.kind) {
    case 'authentication':
      return status === 401 && entry.code === AUTHENTICATION_CODE;
    case 'forbidden':
      return status === 403;
    case 'rateLimited':
      return status === 429;
    case 'validation':
      return status === 400;
    case 'notFound':
      return status === 404;
    case 'conflict':
      return status === 409;
    case 'server':
      return status >= 500 && status <= 599;
    case 'business':
      return status >= 400 && status <= 599 && status !== 401 && status !== 429;
    default:
      return false;
  }
}

function stripForbiddenProps(error: CustomerError): CustomerError {
  const leakKeys = [
    'response',
    'config',
    'cause',
    'raw',
    'token',
    'accessToken',
    'refreshToken',
    'details',
  ] as const;
  const mutable = error as CustomerError & Record<string, unknown>;
  for (const key of leakKeys) {
    if (key in mutable) {
      delete mutable[key];
    }
  }
  return error;
}

export function isWriteHttpMethod(method: string | undefined): boolean {
  const normalized = (method ?? 'GET').toUpperCase();
  return (
    normalized === 'POST' ||
    normalized === 'PUT' ||
    normalized === 'PATCH' ||
    normalized === 'DELETE'
  );
}

export function createCustomerError(
  input: CreateCustomerErrorInput,
): CustomerError {
  const error = new Error(input.message) as CustomerError;
  error.name = CUSTOMER_ERROR_NAME;
  error.kind = input.kind;
  error.fieldErrors = input.fieldErrors ?? {};
  if (input.code) {
    error.code = input.code;
  }
  if (input.httpStatus !== undefined) {
    error.httpStatus = input.httpStatus;
  }
  if (input.correlationId) {
    error.correlationId = input.correlationId;
  }
  if (input.retryAfterSeconds !== undefined) {
    const countdown = countdownSeconds(input.retryAfterSeconds);
    if (countdown !== undefined) {
      error.retryAfterSeconds = countdown;
    }
  }
  return stripForbiddenProps(error);
}

export function isCustomerError(value: unknown): value is CustomerError {
  if (!(value instanceof Error) || value.name !== CUSTOMER_ERROR_NAME) {
    return false;
  }
  const candidate = value as CustomerError;
  return typeof candidate.kind === 'string' && isRecord(candidate.fieldErrors);
}

export function parseAbpErrorResponse(
  body: unknown,
  catalog: PublicErrorCatalogSnapshot,
): ParsedAbpError | null {
  const errorNode = parseErrorBody(body)?.error;
  if (!isRecord(errorNode) || hasInternalKeys(errorNode)) {
    return null;
  }
  const code =
    typeof errorNode.code === 'string' && errorNode.code
      ? errorNode.code
      : undefined;
  const data = parseDataObject(
    errorNode.data,
    allowedDataFields(catalog, code),
  );
  if (data == null) {
    return null;
  }
  const validationErrors = parseValidationErrors(errorNode.validationErrors);
  if (validationErrors == null) {
    return null;
  }
  const message =
    typeof errorNode.message === 'string' &&
    isSafePublicMessage(errorNode.message)
      ? errorNode.message
      : undefined;
  return {
    code,
    message,
    data,
    validationErrors,
  };
}

export function parseOAuthErrorResponse(
  body: unknown,
): ParsedOAuthError | null {
  const parsed = parseErrorBody(body);
  if (!parsed || isRecord(parsed.error)) return null;
  const error =
    typeof parsed.error === 'string' && parsed.error ? parsed.error : undefined;
  const errorDescription =
    typeof parsed.error_description === 'string'
      ? parsed.error_description
      : undefined;
  if (!error && !errorDescription) {
    return null;
  }
  return { error, errorDescription };
}

export function parseClientFailureResult(
  body: unknown,
  catalog: PublicErrorCatalogSnapshot,
): ClientFailureResult | null {
  const parsed = parseErrorBody(body);
  if (!parsed || isRecord(parsed.error)) return null;
  if (typeof parsed.code !== 'string' || !parsed.code) {
    return null;
  }
  if (typeof parsed.message !== 'string') {
    return null;
  }
  if (
    parsed.correlationId != null &&
    typeof parsed.correlationId !== 'string'
  ) {
    return null;
  }
  const data = parseDataObject(
    parsed.data ?? {},
    allowedDataFields(catalog, parsed.code),
  );
  if (data == null) {
    return null;
  }
  return {
    code: parsed.code,
    message: parsed.message,
    correlationId:
      typeof parsed.correlationId === 'string' ? parsed.correlationId : null,
    data,
  };
}

function transportFallbackKind(
  input: NormalizeCustomerErrorInput,
): CustomerErrorKind | undefined {
  if (input.aborted) {
    return 'cancelled';
  }
  const write = isWriteHttpMethod(input.method);
  if (input.timeout) {
    return write ? 'outcomeUnknown' : 'timeout';
  }
  if (
    input.redirectFailed ||
    input.network ||
    input.status === undefined ||
    input.status < 100
  ) {
    return write ? 'outcomeUnknown' : 'network';
  }
  return undefined;
}

export function normalizeCustomerError(
  input: NormalizeCustomerErrorInput,
): CustomerError {
  const now = input.now ?? Date.now();
  const fieldErrorsEmpty: Record<string, string[]> = {};
  const transportKind = transportFallbackKind(input);
  if (transportKind) {
    return createCustomerError({
      message: input.localMessages[transportKind],
      kind: transportKind,
      httpStatus:
        input.status !== undefined && input.status >= 100
          ? input.status
          : undefined,
      fieldErrors: fieldErrorsEmpty,
    });
  }

  const retryHeader = readHeader(input.headers, 'Retry-After');

  if (input.asResultItem) {
    const item = parseClientFailureResult(input.body, input.catalog);
    const entry = item ? findCatalogEntry(input.catalog, item.code) : undefined;
    const accept =
      item &&
      entry &&
      isSafePublicMessage(item.message) &&
      (input.status === undefined ||
        input.status < 400 ||
        isAllowedCombination(entry, input.status));
    const kind = entry?.kind ?? 'business';
    const retryAfterSeconds = resolveRetryAfterSeconds({
      headerValue: retryHeader,
      bodyValue: item?.data.retryAfterSeconds,
      now,
    });
    const correlationId =
      (typeof item?.data.correlationId === 'string' &&
        item.data.correlationId) ||
      item?.correlationId ||
      undefined;
    return createCustomerError({
      message: accept ? item.message : input.localMessages[kind],
      kind,
      code: accept ? item?.code : undefined,
      httpStatus: input.status,
      correlationId,
      retryAfterSeconds,
      fieldErrors: fieldErrorsEmpty,
    });
  }

  const abp = parseAbpErrorResponse(input.body, input.catalog);
  const oauth = abp ? null : parseOAuthErrorResponse(input.body);
  const status = input.status;

  const entry = abp?.code
    ? findCatalogEntry(input.catalog, abp.code)
    : undefined;
  const accepted =
    entry &&
    isAllowedCombination(entry, status) &&
    !(status === 403 && abp?.code === AUTHENTICATION_CODE)
      ? entry
      : undefined;
  const fieldErrors =
    accepted?.kind === 'validation' && abp
      ? toFieldErrors(abp.validationErrors)
      : fieldErrorsEmpty;

  let kind = accepted?.kind;
  if (status === 401) {
    kind = 'authentication';
  } else if (!kind) {
    kind = kindFromOAuthError(oauth?.error, status);
    if (!kind && status !== undefined) {
      kind = kindFromHttpStatus(status, fieldErrors);
    }
    if (!kind) {
      kind = isWriteHttpMethod(input.method) ? 'outcomeUnknown' : 'network';
    }
    if (status === 403 && kind === 'authentication') {
      kind = 'forbidden';
    }
  }

  const retryAfterSeconds = resolveRetryAfterSeconds({
    headerValue: retryHeader,
    bodyValue: abp?.data.retryAfterSeconds,
    now,
  });
  const correlationId =
    typeof abp?.data.correlationId === 'string'
      ? abp.data.correlationId
      : undefined;

  const message =
    accepted && abp?.message ? abp.message : input.localMessages[kind];

  return createCustomerError({
    message,
    kind,
    code: accepted?.code,
    httpStatus: status,
    fieldErrors,
    correlationId,
    retryAfterSeconds,
  });
}
