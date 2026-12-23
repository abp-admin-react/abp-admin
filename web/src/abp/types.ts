import type { ModuleAvailability } from './moduleManagement';

export type PagedResult<T> = {
  items: T[];
  totalCount: number;
};

type AbpCurrentUser = {
  isAuthenticated?: boolean;
  id?: string | null;
  userName?: string | null;
  name?: string | null;
  surName?: string | null;
  email?: string | null;
  emailVerified?: boolean;
  phoneNumber?: string | null;
  phoneNumberVerified?: boolean;
  roles?: string[];
  tenantId?: string | null;
};

export type AbpCurrentTenant = {
  id?: string | null;
  name?: string | null;
  isAvailable?: boolean;
};

export type CookieConsentConfig = {
  isEnabled?: boolean;
  cookiePolicyUrl?: string | null;
  privacyPolicyUrl?: string | null;
  expirationDays?: number;
};

export type AbpApplicationConfiguration = {
  currentUser?: AbpCurrentUser;
  currentTenant?: AbpCurrentTenant;
  auth?: {
    grantedPolicies?: Record<string, boolean>;
  };
  setting?: {
    values?: Record<string, string>;
  };
  features?: {
    values?: Record<string, string>;
  };
  clock?: {
    kind?: string;
    supportsMultipleTimezone?: boolean;
  };
  localization?: {
    languages?: { cultureName: string; displayName: string }[];
    currentCulture?: {
      cultureName?: string;
      displayName?: string;
    };
  };
  extraProperties?: {
    cookieConsent?: CookieConsentConfig;
    employeeSession?: { direct: boolean; isBuiltIn: boolean };
    dataScopeVersion?: string;
    signalr?: {
      enabled?: boolean;
    };
    dataDictionaryTagTypes?: string[];
    modules?: ModuleAvailability;
  };
};

export type FindTenantResult = {
  success: boolean;
  tenantId?: string;
  name?: string;
  isActive?: boolean;
};

export type TenantDto = {
  id: string;
  name: string;
  concurrencyStamp?: string;
  extraProperties?: Record<string, string | null>;
};

export type CreateTenantInput = {
  name: string;
  adminEmailAddress: string;
  adminPassword: string;
  editionId?: string | null;
  packageId?: string | null;
};
