import { Link } from '@umijs/max';
import { Typography } from 'antd';
import type React from 'react';

const CorrelationIdText: React.FC<{
  value?: string | null;
  linkTo?: string;
  linkText: string;
}> = ({ value, linkTo, linkText }) => {
  if (!value) {
    return <span>-</span>;
  }

  return (
    <span>
      <Typography.Text copyable style={{ marginRight: 8 }}>
        {value}
      </Typography.Text>
      {linkTo && (
        <Link to={`${linkTo}?correlationId=${encodeURIComponent(value)}`}>
          {linkText}
        </Link>
      )}
    </span>
  );
};

export default CorrelationIdText;
