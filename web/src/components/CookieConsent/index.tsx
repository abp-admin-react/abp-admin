import { request } from '@umijs/max';
import { Button, Space, Typography } from 'antd';
import Cookies from 'js-cookie';
import type React from 'react';
import { useEffect, useState } from 'react';
import { getApplicationConfiguration } from '@/abp/config';
import type { CookieConsentConfig } from '@/abp/types';

const CONSENT_COOKIE_NAME = '.AbpAdmin.CookieConsent';
const FALLBACK_EXPIRATION_DAYS = 180;

function reserveBannerSpace(banner: HTMLDivElement | null) {
  if (!banner) return;
  const style = document.documentElement.style;
  const property = '--abp-cookie-banner-height';
  const measure = () => {
    style.setProperty(property, `${banner.getBoundingClientRect().height}px`);
  };
  measure();
  const observer = new ResizeObserver(measure);
  observer.observe(banner, { box: 'border-box' });
  return () => {
    observer.disconnect();
    style.removeProperty(property);
  };
}

const CookieConsent: React.FC = () => {
  const [config, setConfig] = useState<CookieConsentConfig>();
  const [dismissed, setDismissed] = useState(false);

  useEffect(() => {
    if (document.cookie.includes(`${CONSENT_COOKIE_NAME}=`)) {
      return;
    }
    getApplicationConfiguration()
      .then((res) => setConfig(res?.extraProperties?.cookieConsent))
      .catch(() => setConfig(undefined));
  }, []);

  if (!config?.isEnabled || dismissed) {
    return null;
  }

  const handleAccept = async () => {
    try {
      await request('/api/app/cookie-consent/accept', { method: 'POST' });
    } catch {
      Cookies.set(CONSENT_COOKIE_NAME, 'accepted', {
        expires: config.expirationDays ?? FALLBACK_EXPIRATION_DAYS,
        path: '/',
        sameSite: 'lax',
      });
    }
    setDismissed(true);
  };

  return (
    <div
      ref={reserveBannerSpace}
      style={{
        position: 'fixed',
        bottom: 0,
        left: 0,
        right: 0,
        zIndex: 1000,
        background: '#fff',
        borderTop: '1px solid #f0f0f0',
        boxShadow: '0 -2px 8px rgba(0,0,0,0.08)',
        padding: '12px 24px',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'space-between',
        flexWrap: 'wrap',
        gap: 12,
      }}
    >
      <Typography.Text>
        本站使用 Cookie 以提升浏览体验。
        {config.cookiePolicyUrl && (
          <Typography.Link
            href={config.cookiePolicyUrl}
            target="_blank"
            style={{ marginLeft: 8 }}
          >
            Cookie 政策
          </Typography.Link>
        )}
        {config.privacyPolicyUrl && (
          <Typography.Link
            href={config.privacyPolicyUrl}
            target="_blank"
            style={{ marginLeft: 8 }}
          >
            隐私政策
          </Typography.Link>
        )}
      </Typography.Text>
      <Space>
        <Button type="primary" onClick={handleAccept}>
          接受
        </Button>
      </Space>
    </div>
  );
};

export default CookieConsent;
