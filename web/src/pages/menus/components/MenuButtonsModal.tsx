import { ArrowDownOutlined, ArrowUpOutlined } from '@ant-design/icons';
import { App, Button, Checkbox, Flex, Modal, Select, Typography } from 'antd';
import { useState } from 'react';
import {
  type MenuSession,
  MENU_TYPE,
  type MenuTreeDto,
  updateMenuButtons,
} from '@/abp/menus';
import { isNotFound } from '@/requestErrorConfig';

type Props = {
  context: MenuSession;
  tree: MenuTreeDto[];
  labels: ReadonlyMap<string, string>;
  initial?: MenuTreeDto;
  onClose: () => void;
  onSaved: (path: string[]) => void;
  onRefresh: () => void;
};

export function canConfigureButtons(menu: MenuTreeDto) {
  return (
    menu.type === MENU_TYPE.Menu &&
    !!menu.concurrencyStamp &&
    !!menu.availableButtonNames?.length &&
    Array.isArray(menu.pagePermissionNames)
  );
}

function buttonPages(
  tree: MenuTreeDto[],
  parent = '',
  ancestors: string[] = [],
): { label: string; value: string; menu: MenuTreeDto; path: string[] }[] {
  return tree.flatMap((menu) => {
    const label = parent ? `${parent} › ${menu.title}` : menu.title;
    const path = [...ancestors, menu.id];
    return [
      ...(canConfigureButtons(menu)
        ? [{ label, value: menu.id, menu, path }]
        : []),
      ...buttonPages(menu.children, label, path),
    ];
  });
}

const same = (a: string[], b: string[]) =>
  a.length === b.length && a.every((key, i) => key === b[i]);

export default function MenuButtonsModal({
  context,
  tree,
  labels,
  initial,
  onClose,
  onSaved,
  onRefresh,
}: Props) {
  const { message } = App.useApp();
  const [pages] = useState(() => buttonPages(tree));
  const [menu, setMenu] = useState(initial);
  const [draft, setDraft] = useState<string[]>();
  const [busy, setBusy] = useState(false);
  const original = menu?.pagePermissionNames ?? [];
  const selected = draft ?? original;
  const available = menu?.availableButtonNames ?? [];
  const checked = new Set(selected);
  const options = [
    ...selected,
    ...available.filter((key) => !checked.has(key)),
  ];
  const dirty = !same(selected, original);

  const move = (i: number, step: 1 | -1) => {
    const next = [...selected];
    [next[i], next[i + step]] = [next[i + step], next[i]];
    setDraft(next);
  };

  const save = async () => {
    if (!menu?.concurrencyStamp || !dirty || busy) return;
    setBusy(true);
    try {
      await updateMenuButtons(
        menu.id,
        {
          permissionNames: same(selected, available) ? null : selected,
          concurrencyStamp: menu.concurrencyStamp,
        },
        context,
      );
      onSaved(pages.find((page) => page.value === menu.id)?.path ?? [menu.id]);
    } catch (error) {
      if (
        isNotFound(error) ||
        (error as { response?: { status?: number } })?.response?.status === 409
      ) {
        message.warning('菜单已变更，请刷新后重新配置按钮');
        onRefresh();
        onClose();
      }
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal
      open
      centered
      title={initial ? `配置按钮 · ${initial.title}` : '配置按钮'}
      width={560}
      onCancel={onClose}
      closable={!busy}
      keyboard={!busy}
      mask={{ closable: false }}
      okText="保存按钮"
      onOk={save}
      okButtonProps={{ disabled: !dirty }}
      confirmLoading={busy}
      cancelButtonProps={{ disabled: busy }}
    >
      <Flex vertical gap={12}>
        {!initial && (
          <Select
            aria-label="所属菜单"
            placeholder="选择所属菜单"
            showSearch={{ optionFilterProp: 'label' }}
            value={menu?.id}
            disabled={busy || dirty}
            options={pages.map(({ label, value }) => ({ label, value }))}
            onChange={(id) => {
              setMenu(pages.find((page) => page.value === id)?.menu);
              setDraft(undefined);
            }}
          />
        )}
        {menu && (
          <>
            <Flex align="center" justify="space-between" gap={8} wrap>
              <Typography.Text type="secondary">
                勾选后列在角色页的对应菜单下。移出不会撤销授权。
              </Typography.Text>
              <Button
                size="small"
                type="link"
                onClick={() => setDraft(available)}
                disabled={busy || same(selected, available)}
              >
                恢复默认
              </Button>
            </Flex>
            <div style={{ maxHeight: '50dvh', overflowY: 'auto' }}>
              {options.map((name, i) => {
                const label = labels.get(name) || name;
                const active = checked.has(name);
                return (
                  <Flex
                    key={name}
                    align="center"
                    gap={8}
                    style={{
                      paddingBlock: 6,
                      borderBlockEnd:
                        '1px solid var(--ant-color-border-secondary)',
                    }}
                  >
                    <Checkbox
                      name={name}
                      checked={active}
                      style={{ flex: 1, minWidth: 0, overflowWrap: 'anywhere' }}
                      disabled={busy}
                      onChange={() =>
                        setDraft(
                          active
                            ? selected.filter((v) => v !== name)
                            : [...selected, name],
                        )
                      }
                    >
                      {label}
                      {label !== name && (
                        <Typography.Text
                          type="secondary"
                          style={{ display: 'block', fontSize: 12 }}
                        >
                          {name}
                        </Typography.Text>
                      )}
                    </Checkbox>
                    {active && available.length > 1 && (
                      <>
                        <Button
                          type="text"
                          aria-label={`上移${label}`}
                          title="上移"
                          icon={<ArrowUpOutlined />}
                          disabled={busy || i === 0}
                          onClick={() => move(i, -1)}
                        />
                        <Button
                          type="text"
                          aria-label={`下移${label}`}
                          title="下移"
                          icon={<ArrowDownOutlined />}
                          disabled={busy || i === selected.length - 1}
                          onClick={() => move(i, 1)}
                        />
                      </>
                    )}
                  </Flex>
                );
              })}
            </div>
          </>
        )}
      </Flex>
    </Modal>
  );
}
