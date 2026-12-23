import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { request } from '@umijs/max';
import Cookies from 'js-cookie';
import { afterEach, describe, expect, it, vi } from 'vitest';
import CookieConsent from './index';

vi.mock('@umijs/max', () => ({ request: vi.fn() }));

const reservedSpace = () =>
  document.documentElement.style.getPropertyValue('--abp-cookie-banner-height');

afterEach(() => {
  vi.mocked(request).mockReset();
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
  Cookies.remove('.AbpAdmin.CookieConsent', { path: '/', sameSite: 'lax' });
});

describe('CookieConsent', () => {
  it('reserves the entire banner height for the sidebar until dismissed', async () => {
    let resize: () => void = () => {};
    const disconnect = vi.fn();
    vi.stubGlobal(
      'ResizeObserver',
      class {
        constructor(callback: () => void) {
          resize = callback;
        }
        observe() {}
        disconnect = disconnect;
      },
    );
    let height = 57;
    vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(
      () => new DOMRect(0, 0, 400, height),
    );
    vi.mocked(request).mockResolvedValue({
      extraProperties: { cookieConsent: { isEnabled: true } },
    });

    render(<CookieConsent />);
    const accept = await screen.findByRole('button', { name: /接\s*受/ });
    expect(request).toHaveBeenCalledWith('/api/abp/application-configuration', {
      method: 'GET',
      params: { includeLocalizationResources: false },
      skipErrorHandler: true,
    });
    expect(reservedSpace()).toBe('57px');
    height = 92.5;
    resize();
    expect(reservedSpace()).toBe('92.5px');
    const writeCookie = vi.spyOn(document, 'cookie', 'set');
    fireEvent.click(accept);
    await waitFor(() => expect(reservedSpace()).toBe(''));
    expect(disconnect).toHaveBeenCalled();
    expect(request).toHaveBeenLastCalledWith('/api/app/cookie-consent/accept', {
      method: 'POST',
    });
    expect(writeCookie).not.toHaveBeenCalled();
  });

  it('确认接口离线时本地记住同意，重新进入不再请求配置或显示横幅', async () => {
    vi.mocked(request)
      .mockResolvedValueOnce({
        extraProperties: {
          cookieConsent: {
            isEnabled: true,
            cookiePolicyUrl: '/cookies',
            privacyPolicyUrl: null,
          },
        },
      })
      .mockRejectedValueOnce(new Error('offline'));

    const view = render(<CookieConsent />);
    expect(
      await screen.findByRole('link', { name: 'Cookie 政策' }),
    ).toHaveAttribute('href', '/cookies');
    expect(screen.queryByRole('link', { name: '隐私政策' })).toBeNull();
    const accept = screen.getByRole('button', { name: /接\s*受/ });
    fireEvent.click(accept);
    await waitFor(() => expect(accept).not.toBeInTheDocument());
    expect(document.cookie).toContain('.AbpAdmin.CookieConsent=accepted');
    view.unmount();

    vi.mocked(request).mockClear();
    render(<CookieConsent />);
    expect(request).not.toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: /接\s*受/ })).toBeNull();
    expect(reservedSpace()).toBe('');
  });

  it.each([
    [3, 3],
    [180, undefined],
  ] as const)('接口失败时记录同意 %i 天', async (days, expirationDays) => {
    vi.mocked(request)
      .mockResolvedValueOnce({
        extraProperties: {
          cookieConsent: { isEnabled: true, expirationDays },
        },
      })
      .mockRejectedValueOnce(new Error('offline'));
    const setCookie = vi
      .spyOn(document, 'cookie', 'set')
      .mockImplementation(() => {});
    const now = Date.now();
    vi.spyOn(Date, 'now').mockReturnValue(now);

    render(<CookieConsent />);
    fireEvent.click(await screen.findByRole('button', { name: /接\s*受/ }));
    await waitFor(() => expect(setCookie).toHaveBeenCalledOnce());

    const [value, ...attributes] = setCookie.mock.calls[0][0].split('; ');
    expect(value).toBe('.AbpAdmin.CookieConsent=accepted');
    expect(attributes).toEqual(
      expect.arrayContaining([
        'path=/',
        'sameSite=lax',
        `expires=${new Date(now + days * 86400000).toUTCString()}`,
      ]),
    );
  });
});
