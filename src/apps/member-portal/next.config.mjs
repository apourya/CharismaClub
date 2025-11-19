/** @type {import('next').NextConfig} */
const nextConfig = {
  experimental: {
    serverActions: {
      allowedOrigins: ["localhost:5010", "localhost:5055", "localhost:5088"]
    }
  },
  eslint: {
    dirs: ["app", "components", "lib"]
  }
};

export default nextConfig;

