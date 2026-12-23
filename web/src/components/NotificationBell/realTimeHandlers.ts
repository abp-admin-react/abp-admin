import { queryClient } from '@/queryClient';
import { myNotificationsQueryKey } from './service';

export const notificationRealTimeHandlers: Record<
  string,
  (...args: any[]) => void
> = {
  ReceiveNotification: () => {
    queryClient.invalidateQueries({ queryKey: myNotificationsQueryKey });
  },
};
