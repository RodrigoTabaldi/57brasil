"use client";

import { useTransition, type FormEvent, type ReactNode } from "react";
import { useRouter } from "next/navigation";

type Props = {
  action: string;
  hash?: string;
  className?: string;
  children: ReactNode;
};

export function CatalogFilterForm({ action, hash = "", className, children }: Props) {
  const router = useRouter();
  const [isPending, startTransition] = useTransition();

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = event.currentTarget;
    const data = new FormData(form);
    const params = new URLSearchParams();
    for (const [key, value] of data.entries()) {
      if (typeof value === "string" && value.trim()) params.set(key, value.trim());
    }
    const target = `${action}${params.size ? `?${params}` : ""}${hash}`;
    startTransition(() => {
      router.push(target);
    });
  }

  function handleChange(event: FormEvent<HTMLFormElement>) {
    const target = event.target;
    if (target instanceof HTMLSelectElement) {
      event.currentTarget.requestSubmit();
    }
  }

  return (
    <form
      className={className}
      action={`${action}${hash}`}
      method="get"
      onSubmit={handleSubmit}
      onChange={handleChange}
      aria-busy={isPending}
      data-pending={isPending ? "true" : undefined}
    >
      {children}
    </form>
  );
}
