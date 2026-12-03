import {
  voucherPermissionDescription,
  VoucherPermissionNotice,
} from '@/pages/finance/vouchers/rolePermissionNotice';
import RolesPage from '@/pages/identity/roles';

const permissionGuidance = {
  Notice: VoucherPermissionNotice,
  description: voucherPermissionDescription,
};

export default function WorkspaceRolesPage() {
  return <RolesPage permissionGuidance={permissionGuidance} />;
}
