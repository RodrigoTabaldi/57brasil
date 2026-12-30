import { NextResponse, type NextRequest } from "next/server";

export function proxy(request: NextRequest) {
  const apiInternalUrl = (process.env.API_INTERNAL_URL ?? "http://127.0.0.1:5250").replace(/\/+$/, "");
  const target = new URL(`${request.nextUrl.pathname}${request.nextUrl.search}`, apiInternalUrl);
  return NextResponse.rewrite(target);
}

export const config = {
  matcher: "/api/:path*",
};
