export type NicknameProperties = { Nickname?: string | null };

type UserIdentity = {
  userName: string;
  email?: string | null;
  id: string;
  nickname?: string | null;
  extraProperties?: NicknameProperties;
};

/** 网格单独投影 nickname；ABP 用户和个人资料 DTO 通过扩展属性携带昵称。 */
export function getNickname(
  user: Pick<UserIdentity, 'nickname' | 'extraProperties'>,
) {
  return user.nickname ?? user.extraProperties?.Nickname ?? undefined;
}

export function userDisplayName(user: UserIdentity) {
  const nickname = getNickname(user);
  if (nickname) return nickname;
  // 旧账号可能用邮箱作为登录名；目录中的邮箱有独立的明文读取权限。
  return /^[^@\r\n]+@[^@\r\n]+$/.test(user.userName.trim()) || !user.userName
    ? '未设置昵称'
    : user.userName;
}

/** 昵称可重复。选人和确认操作时同时显示接口允许返回的邮箱或用户 ID。 */
export function userOptionLabel(user: UserIdentity) {
  const name = userDisplayName(user);
  const identifier =
    user.email && !user.email.includes('*') ? user.email : user.id;
  return name === identifier ? name : `${name} (${identifier})`;
}
