import {
  ModalForm,
  ProCard,
  ProFormSwitch,
  ProFormText,
} from '@ant-design/pro-components';
import { App, Button, Popconfirm } from 'antd';
import type React from 'react';
import { useState } from 'react';
import {
  deleteFeatures,
  type FeatureDto,
  type FeatureGroup,
  getFeatures,
  updateFeatures,
} from '@/abp/features';

type FeatureModalProps = {
  open: boolean;
  title: string;
  providerName: string;
  providerKey?: string;
  onClose: () => void;
};

function isToggle(feature: FeatureDto) {
  const typeName = feature.valueType?.name || '';
  return (
    typeName.includes('Toggle') ||
    feature.value === 'true' ||
    feature.value === 'false'
  );
}

const FeatureModal: React.FC<FeatureModalProps> = ({
  open,
  title,
  providerName,
  providerKey,
  onClose,
}) => {
  const { message } = App.useApp();
  const [groups, setGroups] = useState<FeatureGroup[]>([]);

  const handleReset = async () => {
    await deleteFeatures(providerName, providerKey);
    message.success('已恢复默认');
    onClose();
  };

  return (
    <ModalForm
      title={title}
      open={open}
      width={640}
      modalProps={{ destroyOnHidden: true, onCancel: onClose }}
      request={async () => {
        const result = await getFeatures(providerName, providerKey);
        const nextGroups = result.groups || [];
        setGroups(nextGroups);
        const values: Record<string, string | boolean> = {};
        nextGroups.forEach((group) => {
          (group.features || []).forEach((item) => {
            values[item.name] = isToggle(item)
              ? item.value === 'true'
              : (item.value ?? '');
          });
        });
        return values;
      }}
      onFinish={async (values) => {
        const features = Object.entries(values).map(([name, value]) => ({
          name,
          value:
            typeof value === 'boolean' ? String(value) : String(value ?? ''),
        }));
        await updateFeatures(providerName, providerKey, features);
        message.success('功能已保存');
        onClose();
        return true;
      }}
    >
      <div style={{ textAlign: 'right', marginBottom: 8 }}>
        <Popconfirm
          title="确认恢复默认？"
          description="将清除该层级已保存的全部功能值（含此前保存的所有项）。"
          onConfirm={handleReset}
        >
          <Button size="small">恢复默认</Button>
        </Popconfirm>
      </div>
      <ProCard ghost gutter={[0, 12]} direction="column">
        {groups.map((group) => (
          <ProCard
            key={group.name}
            title={group.displayName}
            size="small"
            headerBordered
            colSpan={24}
          >
            {(group.features || []).map((item) =>
              isToggle(item) ? (
                <ProFormSwitch
                  key={item.name}
                  name={item.name}
                  label={item.displayName || item.name}
                  extra={item.description}
                />
              ) : (
                <ProFormText
                  key={item.name}
                  name={item.name}
                  label={item.displayName || item.name}
                  extra={item.description}
                />
              ),
            )}
          </ProCard>
        ))}
      </ProCard>
    </ModalForm>
  );
};

export default FeatureModal;
