import { Alert, Button } from 'antd';
import type { PermissionGrantInfo } from '@/abp/permissions';

const voucherReverse = 'Finance.Voucher.Reverse';
const voucherView = 'Finance.Voucher.View';

export function voucherPermissionDescription(name: string) {
  return name === voucherReverse ? '执行红冲还需查看凭证权限' : undefined;
}

export function VoucherPermissionNotice({
  permissions,
  changes,
  disabled,
  onChange,
}: {
  permissions: ReadonlyMap<string, PermissionGrantInfo>;
  changes: ReadonlyMap<string, boolean>;
  disabled: boolean;
  onChange: (updates: { name: string; isGranted: boolean }[]) => void;
}) {
  const view = permissions.get(voucherView);
  const reverse = permissions.get(voucherReverse);
  const addingReverse = changes.get(voucherReverse) === true;
  const removingView =
    changes.get(voucherView) === false &&
    (changes.get(voucherReverse) ?? reverse?.isGranted);
  if (!addingReverse && !removingView) return null;

  return (
    <Alert
      type="warning"
      title={addingReverse ? '将新增红冲凭证权限' : '红冲凭证仍需查看权限'}
      description={
        <div>
          执行红冲并生成红字凭证还需「查看凭证」。
          {!(changes.get(voucherView) ?? view?.isGranted) && (
            <div>
              当前角色的草稿缺少此权限。用户也可以通过其他角色获得查看凭证权限。
              {view && view.isEditable !== false && (
                <div>
                  <Button
                    size="small"
                    disabled={disabled}
                    onClick={() =>
                      onChange([{ name: voucherView, isGranted: true }])
                    }
                  >
                    同时授予查看凭证
                  </Button>
                </div>
              )}
            </div>
          )}
        </div>
      }
      showIcon
    />
  );
}
