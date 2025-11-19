import { getSession } from "next-auth/react";

export interface AuthSession {
  user: {
    id: string;
    email: string;
    name: string;
  };
  accessToken: string;
  expires: string;
}

export async function getAuthSession(): Promise<AuthSession | null> {
  const session = await getSession();
  if (!session) return null;
  
  return {
    user: {
      id: session.user?.id || "",
      email: session.user?.email || "",
      name: session.user?.name || "",
    },
    accessToken: session.accessToken as string,
    expires: session.expires as string,
  };
}

export function requireAuth(): AuthSession {
  throw new Error("Not authenticated");
}

