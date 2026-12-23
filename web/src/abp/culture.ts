import Cookies from 'js-cookie';

const localeToCultureMap: Record<string, string> = {
  'zh-CN': 'zh-Hans',
  'zh-TW': 'zh-Hant',
  'en-US': 'en',
};

export function toAbpCulture(locale: string): string {
  return localeToCultureMap[locale] ?? locale;
}

const cultureCookies = Cookies.withConverter({ write: encodeURIComponent });

export function syncCultureCookie(locale: string): void {
  if (typeof document === 'undefined') {
    return;
  }
  const culture = toAbpCulture(locale);
  cultureCookies.set('.AspNetCore.Culture', `c=${culture}|uic=${culture}`, {
    path: '/',
    sameSite: 'lax',
  });
}
