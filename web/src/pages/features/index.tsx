import { PageContainer, ProCard } from '@ant-design/pro-components';
import { useIntl } from '@umijs/max';
import { Button } from 'antd';
import type React from 'react';
import { useState } from 'react';
import FeatureModal from '@/components/FeatureModal';

const FeaturesPage: React.FC = () => {
  const [open, setOpen] = useState(true);
  const intl = useIntl();
  const title = intl.formatMessage({
    id: 'menu.navigation.features',
    defaultMessage: '平台功能与额度',
  });

  return (
    <PageContainer title={title}>
      <ProCard>
        <p>
          这里的配置只对平台自身生效。要调整租户额度，请打开「租户」或「租户功能版本」。
        </p>
        <Button type="primary" onClick={() => setOpen(true)}>
          编辑功能配置
        </Button>
      </ProCard>
      <FeatureModal
        open={open}
        title={`${title}（仅平台自身生效）`}
        providerName="T"
        onClose={() => setOpen(false)}
      />
    </PageContainer>
  );
};

export default FeaturesPage;
