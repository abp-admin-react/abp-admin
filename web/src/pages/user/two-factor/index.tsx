import { Helmet, history, useModel } from '@umijs/max';
import { App, Button, Card, Input, Space, Typography } from 'antd';
import { createStyles } from 'antd-style';
import React, { useEffect, useState } from 'react';
import {
  getTwoFactorStatus,
  sendTwoFactorCode,
  verifyTwoFactorCode,
} from '@/abp/account';
import { DEFAULT_LANDING_PATH } from '@/utils/redirect';
import Settings from '../../../../config/defaultSettings';

const useStyles = createStyles(() => ({
  container: {
    display: 'flex',
    flexDirection: 'column',
    minBlockSize: '100dvh',
    overflow: 'auto',
    backgroundImage:
      "url('https://mdn.alipayobjects.com/yuyan_qk0oxh/afts/img/V-_oS6r-i7wAAAAAAAAAAAAAFl94AQBr')",
    backgroundSize: '100% 100%',
  },
}));

/** 面向已登录用户的 SPA 验码页。OIDC 登录时的双因素验证由后端账户页处理。 */
const TwoFactorVerification: React.FC = () => {
  const { styles } = useStyles();
  const { message } = App.useApp();
  const { initialState } = useModel('@@initialState');
  const [code, setCode] = useState('');
  const [loading, setLoading] = useState(false);
  const [sending, setSending] = useState(false);
  const [countdown, setCountdown] = useState(0);
  const [provider, setProvider] = useState<'Email' | 'Phone'>('Email');

  const currentUser = initialState?.currentUser;
  const userId = currentUser?.userid;

  useEffect(() => {
    if (!userId) {
      message.error('请先登录');
      history.replace('/user/login');
      return;
    }

    getTwoFactorStatus()
      .then((status) => {
        if (!status.twoFactorEnabled) {
          message.info('您未启用双因素认证');
          history.replace('/');
          return;
        }

        if (status.emailConfirmed) {
          setProvider('Email');
        } else if (status.phoneNumberConfirmed) {
          setProvider('Phone');
        } else {
          message.error('您未确认邮箱或手机号，无法使用双因素认证');
          history.replace('/');
        }
      })
      .catch(() => {
        message.error('获取双因素认证状态失败');
        history.replace('/');
      });
  }, [userId, message]);

  useEffect(() => {
    if (countdown > 0) {
      const timer = setTimeout(() => setCountdown(countdown - 1), 1000);
      return () => clearTimeout(timer);
    }
    return undefined;
  }, [countdown]);

  const handleSendCode = async () => {
    if (!userId) return;

    setSending(true);
    try {
      // 收件人由服务端取当前登录用户，入参只传通道
      await sendTwoFactorCode({ provider });
      message.success(
        `验证码已发送到您的${provider === 'Email' ? '邮箱' : '手机'}`,
      );
      setCountdown(60);
    } catch {
      // 错误由全局 errorHandler 统一提示
    } finally {
      setSending(false);
    }
  };

  const handleVerify = async () => {
    if (!userId || !code) {
      message.error('请输入验证码');
      return;
    }

    setLoading(true);
    try {
      await verifyTwoFactorCode({ code, provider });
      message.success('验证成功');

      history.replace(DEFAULT_LANDING_PATH);
    } catch {
      // 错误由全局 errorHandler 统一提示
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className={styles.container} id="app-main" tabIndex={-1}>
      <Helmet>
        <title>双因素认证 - {Settings.title}</title>
      </Helmet>
      <div style={{ flex: 1, padding: '64px 16px' }}>
        <Card style={{ maxWidth: 420, margin: '0 auto' }} title="双因素认证">
          <form
            onSubmit={(event) => {
              event.preventDefault();
              void handleVerify();
            }}
          >
            <Space
              orientation="vertical"
              size="middle"
              style={{ width: '100%' }}
            >
              <label htmlFor="two-factor-otp">6 位验证码</label>
              <Typography.Paragraph id="two-factor-otp-hint" type="secondary">
                您的账户已启用双因素认证，请输入发送到您
                {provider === 'Email' ? '邮箱' : '手机'}
                的验证码。
              </Typography.Paragraph>
              <Button
                htmlType="button"
                block
                loading={sending}
                disabled={countdown > 0}
                onClick={handleSendCode}
              >
                {countdown > 0 ? `重新发送 (${countdown}s)` : '发送验证码'}
              </Button>
              <Input
                id="two-factor-otp"
                name="otp"
                type="text"
                autoComplete="one-time-code"
                inputMode="numeric"
                pattern="\d{6}"
                maxLength={6}
                required
                aria-describedby="two-factor-otp-hint"
                autoCapitalize="none"
                autoCorrect="off"
                spellCheck={false}
                value={code}
                onChange={(e) => setCode(e.target.value)}
                size="large"
                style={{
                  fontFamily: 'ui-monospace, monospace',
                  fontSize: '1.25rem',
                  minBlockSize: 48,
                }}
              />
              <Button
                type="primary"
                htmlType="submit"
                block
                loading={loading}
                disabled={code?.length !== 6}
              >
                验证
              </Button>
              <Button
                type="link"
                htmlType="button"
                block
                onClick={() => history.push('/user/login')}
              >
                返回登录
              </Button>
            </Space>
          </form>
        </Card>
      </div>
    </div>
  );
};

export default TwoFactorVerification;
