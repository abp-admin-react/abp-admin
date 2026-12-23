import { ModalForm, ProFormSelect } from '@ant-design/pro-components';
import { useQuery } from '@tanstack/react-query';
import { App, Button, Typography } from 'antd';
import type React from 'react';
import { useState } from 'react';
import { applyTenantPackage, previewTenantPackage } from '@/abp/tenantPackages';
import type { TenantDto } from '@/abp/types';
import { RequestSessionContextChangedError } from '@/requestErrorConfig';
import { TENANT_PROP } from '../constants';
import { useTenantPackageOptions } from '../hooks/useTenantPackageOptions';

type ApplyPackageModalProps = {
  actorId: string;
  record: TenantDto;
  onSuccess: () => void;
};

const fullMenu = 'full-menu';

const ApplyPackageModal: React.FC<ApplyPackageModalProps> = ({
  actorId,
  record,
  onSuccess,
}) => {
  const { message } = App.useApp();
  const [open, setOpen] = useState(false);
  const { options, loading, failed, searching, search, onOpenChange, refetch } =
    useTenantPackageOptions(open);
  const [choice, setChoice] = useState<string>();
  const [applyError, setApplyError] = useState<string>();
  const [saving, setSaving] = useState(false);
  const preview = useQuery({
    enabled: open && !!choice,
    queryKey: ['tenant-package-preview', actorId, record.id, choice],
    queryFn: ({ signal }) =>
      previewTenantPackage(
        record.id,
        choice && choice !== fullMenu ? choice : null,
        actorId,
        signal,
      ),
    staleTime: Infinity,
    gcTime: 0,
    retry: false,
  });
  const stamp = preview.data?.previewStamp;
  const ready =
    !!stamp &&
    preview.isSuccess &&
    !preview.isFetching &&
    !applyError &&
    !saving;

  return (
    <ModalForm<{ packageId: string }>
      title={`应用套餐 - ${record.name}`}
      trigger={
        <Button type="link" size="small" style={{ paddingInline: 0 }}>
          应用套餐
        </Button>
      }
      open={open}
      onOpenChange={(next) => {
        setOpen(next);
        if (!next) {
          setChoice(undefined);
          setApplyError(undefined);
        }
      }}
      onValuesChange={(_, values) => {
        setApplyError(undefined);
        setChoice(values.packageId);
      }}
      modalProps={{
        destroyOnHidden: true,
        closable: !saving,
        keyboard: !saving,
        mask: { closable: !saving },
      }}
      submitter={{
        searchConfig: { submitText: '重置租户菜单' },
        submitButtonProps: { disabled: !!choice && !ready, danger: true },
        resetButtonProps: { disabled: saving },
      }}
      onFinish={async ({ packageId }) => {
        if (!packageId || packageId !== choice || !ready || !stamp)
          return false;
        setSaving(true);
        try {
          await applyTenantPackage(
            record.id,
            packageId === fullMenu ? null : packageId,
            stamp,
            actorId,
          );
        } catch (error) {
          const status = (error as { response?: { status?: number } } | null)
            ?.response?.status;
          setApplyError(
            error instanceof RequestSessionContextChangedError
              ? error.message
              : status === 409
                ? '租户或菜单已变化，本次未重置。请重新预览后再确认。'
                : status === 403
                  ? '没有权限重置该租户的菜单。'
                  : '未能确认重置结果，请重新预览并核对菜单。',
          );
          return false;
        } finally {
          setSaving(false);
        }
        message.success(
          packageId === fullMenu
            ? '租户已恢复全量菜单'
            : '已按套餐重置租户菜单',
        );
        onSuccess();
        return true;
      }}
    >
      <Typography.Paragraph>
        当前来源为
        {record.extraProperties?.[TENANT_PROP.PackageName] ?? '全量菜单'}。
      </Typography.Paragraph>
      <Typography.Paragraph type="warning">
        此操作会覆盖该租户现有的菜单配置，保留角色的功能权限。
      </Typography.Paragraph>
      <ProFormSelect
        name="packageId"
        disabled={saving}
        label="菜单来源"
        placeholder="请选择菜单来源"
        rules={[{ required: true, message: '请选择套餐或全量菜单' }]}
        options={[
          ...options,
          ...(searching || failed || loading
            ? []
            : [{ value: fullMenu, label: '取消套餐并重置为全量菜单' }]),
        ]}
        fieldProps={{ showSearch: search, loading, onOpenChange }}
        extra={
          failed && (
            <Button type="link" onClick={() => refetch()}>
              套餐加载失败，重试
            </Button>
          )
        }
      />
      {choice && (
        <div aria-live="polite">
          {preview.isFetching ? (
            '正在比较页面…'
          ) : preview.isError || !stamp || applyError ? (
            <Typography.Text type="danger">
              {preview.isError
                ? preview.error instanceof RequestSessionContextChangedError
                  ? preview.error.message
                  : '预览失败，请重试。'
                : (applyError ?? '预览未包含版本，请重试。')}
              <Button
                type="link"
                onClick={async () => {
                  const result = await preview.refetch();
                  if (result.isSuccess) setApplyError(undefined);
                }}
              >
                {applyError ? '重新预览' : '重试'}
              </Button>
            </Typography.Text>
          ) : (
            preview.data && (
              <>
                <Typography.Paragraph>
                  新增 {preview.data.added.length} 页，移除{' '}
                  {preview.data.removed.length} 页。功能版本和期限保持不变。
                </Typography.Paragraph>
                <Typography.Paragraph type="secondary">
                  按配置路径比较，含隐藏和停用页。相同路径的名称、排序和配置也会重置。
                </Typography.Paragraph>
                {preview.data.added.length + preview.data.removed.length >
                  0 && (
                  <details>
                    <summary style={{ cursor: 'pointer' }}>
                      查看页面变化
                    </summary>
                    <ul>
                      {preview.data.removed.map((item) => (
                        <li key={`remove-${item}`}>移除 {item}</li>
                      ))}
                      {preview.data.added.map((item) => (
                        <li key={`add-${item}`}>新增 {item}</li>
                      ))}
                    </ul>
                  </details>
                )}
              </>
            )
          )}
        </div>
      )}
    </ModalForm>
  );
};

export default ApplyPackageModal;
