import { act, fireEvent, render, screen } from '@testing-library/react';
import { StrictMode } from 'react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { setStoredTenant } from '@/abp/tenant';
import Callback from './index';

const { completeLogin, replace } = vi.hoisted(() => ({
  completeLogin: vi.fn(),
  replace: vi.fn(),
}));

vi.mock('@umijs/max', () => ({ history: { replace } }));
vi.mock('@/abp/oidc', () => ({ completeLogin }));

describe('OpenIddict 登录回调', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    vi.resetAllMocks();
    setStoredTenant(null);
  });

  it('严格模式下只兑换一次授权码，会话建立后才替换回调页进入工作台', async () => {
    const session = Promise.withResolvers<void>();
    completeLogin.mockReturnValueOnce(session.promise);
    const navigate = vi
      .spyOn(window.location, 'replace')
      .mockReturnValue(undefined);

    render(
      <StrictMode>
        <Callback />
      </StrictMode>,
    );

    expect(completeLogin).toHaveBeenCalledTimes(1);
    expect(navigate).not.toHaveBeenCalled();
    await act(async () => session.resolve());
    expect(navigate).toHaveBeenCalledExactlyOnceWith('/welcome');
    expect(replace).not.toHaveBeenCalled();
  });

  it.each([
    { tenant: null, login: '/user/login' },
    { tenant: { id: 'shop', name: 'demo' }, login: '/user/login?tenant=demo' },
  ])('回调失败时留在错误页，可手动返回 $login', async ({ tenant, login }) => {
    setStoredTenant(tenant);
    completeLogin.mockRejectedValueOnce(new Error('授权已过期'));
    const navigate = vi
      .spyOn(window.location, 'replace')
      .mockReturnValue(undefined);

    render(<Callback />);

    expect(await screen.findByText('登录失败')).toBeVisible();
    expect(screen.getByText('授权已过期')).toBeVisible();
    expect(replace).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: '返回登录' }));
    expect(replace).toHaveBeenCalledExactlyOnceWith(login);
    expect(navigate).not.toHaveBeenCalled();
  });
});
