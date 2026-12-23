import { request } from '@umijs/max';

export type MenuSession = {
  expectedUserId: string;
  expectedTenantId: string | null;
};

export const MENU_TYPE = {
  Catalog: 1,
  Menu: 2,
} as const;

export type MenuTypeValue = (typeof MENU_TYPE)[keyof typeof MENU_TYPE];

export type MenuDto = {
  id: string;
  tenantId?: string | null;
  parentId?: string | null;
  type: number;
  title: string;
  name?: string | null;
  path?: string | null;
  icon?: string | null;
  orderNo: number;
  isHide: boolean;
  isEnabled: boolean;
  permissionName?: string | null;
  anyPermissionNames?: string[];
  remark?: string | null;
  concurrencyStamp?: string | null;
};

export type MenuTreeDto = MenuDto & {
  pagePermissionNames?: string[];
  availableButtonNames?: string[] | null;
  children: MenuTreeDto[];
};

export type MenuButtonsUpdateDto = {
  permissionNames: string[] | null;
  concurrencyStamp: string;
};

export type MenuCreateDto = Omit<
  Partial<MenuDto>,
  'id' | 'tenantId' | 'anyPermissionNames' | 'concurrencyStamp'
> & {
  title: string;
  type: number;
};

export type MenuUpdateDto = MenuCreateDto & {
  concurrencyStamp?: string | null;
};

export type PermissionOptionDto = {
  name: string;
  displayName: string;
  parentName?: string | null;
};

export type MyMenuItemDto = {
  title: string;
  isCustomTitle?: boolean;
  templateKey?: string | null;
  name?: string | null;
  path?: string | null;
  icon?: string | null;
  children: MyMenuItemDto[];
};

const BASE = '/api/app/menu';
const MY_BASE = '/api/app/my-menu';

export async function getMenuTree(signal?: AbortSignal, context?: MenuSession) {
  return request<{ items: MenuTreeDto[] }>(`${BASE}/tree`, {
    method: 'GET',
    signal,
    ...context,
    showRequestError: true,
  });
}

export async function createMenu(data: MenuCreateDto, context: MenuSession) {
  return request<MenuDto>(BASE, {
    ...context,
    showRequestError: true,
    method: 'POST',
    data,
  });
}

export async function updateMenu(
  id: string,
  data: MenuUpdateDto,
  context: MenuSession,
) {
  return request<MenuDto>(`${BASE}/${id}`, {
    ...context,
    showRequestError: true,
    method: 'PUT',
    data,
  });
}

export async function updateMenuButtons(
  id: string,
  data: MenuButtonsUpdateDto,
  context: MenuSession,
) {
  return request<void>(`${BASE}/${id}/buttons`, {
    ...context,
    showRequestError: true,
    method: 'PUT',
    data,
  });
}

export async function deleteMenu(id: string, context: MenuSession) {
  return request(`${BASE}/${id}`, {
    ...context,
    showRequestError: true,
    method: 'DELETE',
  });
}

export async function getPermissionOptions(context?: MenuSession) {
  return request<{ items: PermissionOptionDto[] }>(
    `${BASE}/permission-options`,
    {
      method: 'GET',
      ...context,
      showRequestError: true,
    },
  );
}

export async function getMyMenu() {
  return request<{ items: MyMenuItemDto[] }>(`${MY_BASE}`, { method: 'GET' });
}
