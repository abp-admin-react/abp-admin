import { Tag } from 'antd';

export default function StatusTag({ success }: { success?: boolean | null }) {
  if (success === null || success === undefined) {
    return <Tag color="processing">待发送</Tag>;
  }
  return success ? (
    <Tag color="success">成功</Tag>
  ) : (
    <Tag color="error">失败</Tag>
  );
}
