import { QuestionCircleOutlined } from '@ant-design/icons';
import { Button, Popover } from 'antd';
import { createContext, type ReactNode, useContext } from 'react';
import { createPortal } from 'react-dom';

export const WorkspaceHelp = createContext<{
  slot: HTMLSpanElement | null;
  label: string;
} | null>(null);

export function PageHelp({ children }: { children: ReactNode }) {
  return (
    <Popover
      trigger="click"
      placement="bottom"
      content={
        <div
          style={{
            maxWidth: 'min(420px, 100vw - 48px)',
            maxHeight: '65dvh',
            overflowY: 'auto',
            lineHeight: 1.7,
          }}
        >
          {children}
        </div>
      }
    >
      <Button
        type="text"
        size="small"
        aria-label="页面说明"
        icon={<QuestionCircleOutlined />}
      />
    </Popover>
  );
}

function PageTitle({
  parent,
  title,
  help,
}: {
  parent: string;
  title: ReactNode;
  help: ReactNode;
}) {
  const workspace = useContext(WorkspaceHelp);
  const button = (
    <PageHelp key={typeof title === 'string' ? title : undefined}>
      {help}
    </PageHelp>
  );
  if (workspace?.slot && workspace.label === title) {
    return createPortal(button, workspace.slot);
  }
  return (
    <span className="admin-page-title" title={parent}>
      <span aria-current="page">{title}</span>
      {button}
    </span>
  );
}

export function pageBreadcrumb(
  parent: string,
  title: ReactNode,
  help: ReactNode,
) {
  return {
    items: [{ title: <PageTitle parent={parent} title={title} help={help} /> }],
  };
}
