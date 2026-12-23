import { FileOutlined } from '@ant-design/icons';
import { Image } from 'antd';
import type React from 'react';

const FileThumbnailCell: React.FC<{
  thumbnailUrl?: string;
  fileName?: string;
  onPreview?: () => void;
}> = ({ thumbnailUrl, fileName, onPreview }) => {
  if (!thumbnailUrl) {
    return <FileOutlined style={{ fontSize: 20, color: '#bfbfbf' }} />;
  }

  return (
    <Image
      src={thumbnailUrl}
      alt={fileName}
      width={40}
      height={40}
      style={{ objectFit: 'cover', borderRadius: 4, cursor: 'pointer' }}
      preview={false}
      onClick={onPreview}
      placeholder
    />
  );
};

export default FileThumbnailCell;
