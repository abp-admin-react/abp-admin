import {
  ModalForm,
  ProFormDateTimePicker,
  ProFormSelect,
} from '@ant-design/pro-components';
import { App, Button, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { updateTenantSubscription } from '@/abp/tenants';
import type { TenantDto } from '@/abp/types';
import { parseApiDate } from '@/utils/time';
import { TENANT_PROP } from '../constants';

type TenantEditionFormProps = {
  record: TenantDto;
  editions?: { id: string; displayName: string }[];
  canChangeExpiry: boolean;
  onSuccess: () => void;
};

export default function TenantEditionForm({
  record,
  editions,
  canChangeExpiry,
  onSuccess,
}: TenantEditionFormProps) {
  const { message } = App.useApp();
  const edition = record.extraProperties?.[TENANT_PROP.EditionId] || null;
  const expiry = record.extraProperties?.[TENANT_PROP.EditionEndDateUtc];
  const initialExpiry = parseApiDate(expiry)?.local() ?? null;
  const stamp = record.concurrencyStamp;
  return (
    <ModalForm<{ editionId?: string; editionEndDateUtc?: Dayjs }>
      title={`版本与续期 · ${record.name}`}
      trigger={
        <Button type="link" size="small" disabled={!stamp}>
          版本与续期
        </Button>
      }
      modalProps={{ destroyOnHidden: true }}
      dateFormatter={false}
      submitter={{ searchConfig: { submitText: '保存变更' } }}
      initialValues={{ editionId: edition, editionEndDateUtc: initialExpiry }}
      onFinish={async (values) => {
        if (!stamp) return false;
        const next = values.editionId || null;
        const until = values.editionEndDateUtc?.toISOString() ?? null;
        const changeEdition = !!editions && next !== edition;
        const changeExpiry =
          canChangeExpiry && until !== (initialExpiry?.toISOString() ?? null);
        if (!changeEdition && !changeExpiry) return true;
        await updateTenantSubscription(record.id, {
          concurrencyStamp: stamp,
          changeEdition,
          changeExpiry,
          ...(changeEdition && { editionId: next }),
          ...(changeExpiry && { editionEndDateUtc: until }),
        });
        message.success('已保存版本与期限');
        onSuccess();
        return true;
      }}
    >
      {editions && (
        <ProFormSelect
          name="editionId"
          label="功能版本"
          placeholder="未分配版本"
          allowClear
          options={editions.map((item) => ({
            label: item.displayName,
            value: item.id,
          }))}
        />
      )}
      {canChangeExpiry && (
        <ProFormDateTimePicker
          name="editionEndDateUtc"
          label="版本到期时间"
          placeholder="不限制期限"
          extra="按本地时间填写，清空后不限制期限。到期后功能回落，保留版本关联。"
        />
      )}
      <Typography.Text type="secondary">
        租户激活状态和菜单套餐保持不变。
      </Typography.Text>
    </ModalForm>
  );
}
