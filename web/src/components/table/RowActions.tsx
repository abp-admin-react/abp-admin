import { DownOutlined } from '@ant-design/icons';
import { Button, Flex, Popover } from 'antd';
import { Children, type ReactNode } from 'react';

export default function RowActions({
  name,
  children,
}: {
  name: string;
  children: ReactNode;
}) {
  const actions = Children.toArray(children);
  if (!actions.length) return null;
  return (
    <Flex align="center" gap={6}>
      {actions.length <= 2 ? (
        actions
      ) : (
        <>
          {actions[0]}
          <Popover
            trigger="click"
            placement="left"
            fresh
            content={
              <Flex vertical align="start" gap={4}>
                {actions.slice(1)}
              </Flex>
            }
          >
            <Button size="small" type="link" aria-label={`更多操作 ${name}`}>
              更多 <DownOutlined aria-hidden />
            </Button>
          </Popover>
        </>
      )}
    </Flex>
  );
}
