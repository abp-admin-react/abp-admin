import { Typography } from 'antd';

type Props = {
  required?: string | null;
  any?: string[];
  labels?: ReadonlyMap<string, string>;
};

export function MenuConditions({ required, any = [], labels }: Props) {
  const item = (name: string) => (
    <span key={name} title={name}>
      {labels?.get(name) || name}
    </span>
  );
  if (!required && !any.length)
    return <Typography.Text type="secondary">无权限条件</Typography.Text>;
  const included = !!required && any.includes(required);
  const other = any.filter((name) => name !== required);
  const qualifier = included
    ? '其他可选权限'
    : required
      ? '还需任一'
      : '满足任一';
  return (
    <div style={{ overflowWrap: 'anywhere' }}>
      {required && (
        <div>
          <Typography.Text type="secondary">必须具备</Typography.Text>{' '}
          {item(required)}
        </div>
      )}
      {other.length > 3 ? (
        <details>
          <summary style={{ cursor: 'pointer' }}>
            {qualifier}（共 {other.length} 项）
          </summary>
          <ul style={{ marginBlock: 0, paddingInlineStart: '1.5em' }}>
            {other.map((name) => (
              <li key={name}>{item(name)}</li>
            ))}
          </ul>
        </details>
      ) : (
        other.length > 0 && (
          <div>
            <Typography.Text type="secondary">{qualifier}</Typography.Text>{' '}
            {other.map((name, index) => (
              <span key={name}>
                {index > 0 && ' / '}
                {item(name)}
              </span>
            ))}
          </div>
        )
      )}
    </div>
  );
}
