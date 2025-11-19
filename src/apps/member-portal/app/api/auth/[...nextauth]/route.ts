import NextAuth, { NextAuthOptions } from "next-auth";
import { NextRequest } from "next/server";

const authOptions: NextAuthOptions = {
  providers: [
    {
      id: "charisma",
      name: "Charisma",
      type: "oauth",
      wellKnown: process.env.NEXT_PUBLIC_IDENTITY_SERVICE_URL
        ? `${process.env.NEXT_PUBLIC_IDENTITY_SERVICE_URL}/.well-known/openid-configuration`
        : "http://localhost:5000/.well-known/openid-configuration",
      clientId: process.env.OAUTH_CLIENT_ID || "charisma-dev",
      clientSecret: process.env.OAUTH_CLIENT_SECRET || "charisma-dev-secret",
      authorization: {
        params: {
          scope: "openid profile loyalty.read loyalty.write ledger.read",
        },
      },
      idToken: true,
      checks: ["pkce", "state"],
    },
  ],
  callbacks: {
    async jwt({ token, account }) {
      if (account) {
        token.accessToken = account.access_token;
        token.idToken = account.id_token;
      }
      return token;
    },
    async session({ session, token }) {
      if (token) {
        session.accessToken = token.accessToken as string;
        session.user = {
          ...session.user,
          id: token.sub || "",
        };
      }
      return session;
    },
  },
  pages: {
    signIn: "/auth/signin",
  },
};

const handler = NextAuth(authOptions);

export { handler as GET, handler as POST };

