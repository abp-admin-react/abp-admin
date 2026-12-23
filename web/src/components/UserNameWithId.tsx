import type { ProColumns } from '@ant-design/pro-components';
import { Typography } from 'antd';

type Props = {
  id?: string | null;
  name?: string | null;
  kind?: '用户' | '员工' | '会员';
};

export default function UserNameWithId({ id, name, kind = '用户' }: Props) {
  if (!id) return name || '—';
  const label = name || (id.length > 16 ? `ID …${id.slice(-8)}` : id);
  const target = `${kind} ID（${label}）`;
  return (
    <span className="user-with-id">
      <Typography.Text ellipsis title={name ? `${name} · ${id}` : id}>
        {label}
      </Typography.Text>
      <Typography.Text
        key={`${id}/${target}`}
        style={{ flexShrink: 0 }}
        copyable={{
          text: id,
          tooltips: [`复制${target}`, `已复制${target}`],
        }}
      />
    </span>
  );
}

export function userIdColumn<
  T extends { userId?: string | null; userDisplayName?: string | null },
>(multiple: number, width = 170): ProColumns<T> {
  return {
    sorter: { multiple },
    title: '用户',
    formItemProps: { label: '用户 ID' },
    tooltip: '按用户 ID 筛选和排序',
    dataIndex: 'userId',
    width,
    render: (_, row) => (
      <UserNameWithId id={row.userId} name={row.userDisplayName} />
    ),
  };
}
