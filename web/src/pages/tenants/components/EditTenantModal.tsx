import {
  ModalForm,
  ProFormDateTimePicker,
  ProFormDependency,
  ProFormSelect,
  ProFormText,
} from '@ant-design/pro-components';
import { App, Button } from 'antd';
import type React from 'react';
import { updateTenant } from '@/abp/tenants';
import type { TenantDto } from '@/abp/types';
import { useDictionary } from '@/hooks/useDictionary';
import { parseApiDate } from '@/utils/time';
import { TENANT_PROP } from '../constants';

const ACTIVATION_STATES: Record<number, { color: string; text: string }> = {
  0: { color: 'green', text: '激活' },
  1: { color: 'orange', text: '限时激活' },
  2: { color: 'red', text: '已停用' },
};

type EditTenantModalProps = {
  record: TenantDto;
  onSuccess: () => void;
};

const EditTenantModal: React.FC<EditTenantModalProps> = ({
  record,
  onSuccess,
}) => {
  const { message } = App.useApp();
  const activationDict = useDictionary('TenantActivationState');

  return (
    <ModalForm
      title="编辑租户"
      dateFormatter={false}
      modalProps={{ destroyOnHidden: true }}
      trigger={
        <Button type="link" size="small">
          编辑
        </Button>
      }
      initialValues={{
        name: record.name,
        activationState: Number(
          record.extraProperties?.[TENANT_PROP.ActivationState] ?? 0,
        ),
        activationEndDate: parseApiDate(
          record.extraProperties?.[TENANT_PROP.ActivationEndDate],
        )?.local(),
      }}
      onFinish={async (values) => {
        await updateTenant(record.id, {
          name: values.name,
          concurrencyStamp: record.concurrencyStamp,
          extraProperties: {
            [TENANT_PROP.ActivationState]: values.activationState ?? 0,
            [TENANT_PROP.ActivationEndDate]:
              values.activationState === 1
                ? (values.activationEndDate?.toISOString() ?? null)
                : null,
          },
        });
        message.success('已更新');
        onSuccess();
        return true;
      }}
    >
      <ProFormText
        name="name"
        label="名称"
        rules={[{ required: true, message: '请输入租户名称' }]}
      />
      <ProFormSelect
        name="activationState"
        label="激活状态"
        tooltip="控制租户能否登录。调整功能版本请使用版本与续期。"
        allowClear={false}
        options={
          activationDict.items.length > 0
            ? activationDict.items.map((it) => ({
                label: it.displayText,
                value: Number(it.code),
              }))
            : Object.entries(ACTIVATION_STATES).map(([value, config]) => ({
                label: config.text,
                value: Number(value),
              }))
        }
      />
      <ProFormDependency name={['activationState']}>
        {({ activationState }) =>
          activationState === 1 ? (
            <ProFormDateTimePicker
              name="activationEndDate"
              label="激活到期时间"
              rules={[{ required: true, message: '请选择激活到期时间' }]}
            />
          ) : null
        }
      </ProFormDependency>
    </ModalForm>
  );
};

export { ACTIVATION_STATES };
export default EditTenantModal;
