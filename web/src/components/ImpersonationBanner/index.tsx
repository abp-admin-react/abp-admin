import { Alert, App, Button } from 'antd';
import type React from 'react';
import { useEffect, useState } from 'react';
import { backToMyAccount } from '@/abp/account';
import { applyImpersonatedTokens, getImpersonatorUserId } from '@/abp/oidc';

const ImpersonationBanner: React.FC = () => {
  const { message } = App.useApp();
  const [impersonatorUserId, setImpersonatorUserId] = useState<string>();
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    getImpersonatorUserId()
      .then(setImpersonatorUserId)
      .catch(() => undefined);
  }, []);

  if (!impersonatorUserId) {
    return null;
  }

  const handleBack = async () => {
    setLoading(true);
    try {
      const result = await backToMyAccount();
      await applyImpersonatedTokens(result);
      message.success('已返回您的原始身份');
      window.location.reload();
    } catch {} finally {
      setLoading(false);
    }
  };

  return (
    <Alert
      banner
      type="warning"
      closable={false}
      title="您正在以模拟身份操作，所有操作将记录到审计日志"
      action={
        <Button size="small" loading={loading} onClick={handleBack}>
          返回我的身份
        </Button>
      }
    />
  );
};

export default ImpersonationBanner;
