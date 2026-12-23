export const DEFAULT_LANDING_PATH = '/welcome';
export const LOGIN_RETRY_PATH = '/user/login?retry=1';

export function isSafeMenuPath(path?: string | null): path is string {
  if (!path?.startsWith('/')) return false;
  try {
    const { origin } = window.location;
    return new URL(path, origin).origin === origin;
  } catch {
    return false;
  }
}
