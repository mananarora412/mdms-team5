import * as React from "react";
import { ChevronLeft, ChevronRight, MoreHorizontal } from "lucide-react";
import { useTranslation } from "react-i18next";

import { formatLocalizedNumber } from "../../i18n/format";

import { cn } from "../../utils/cn";
import { buttonVariants, type ButtonProps } from "./button";

const Pagination = ({ className, ...props }: React.ComponentProps<"nav">) => {
  const { t } = useTranslation();
  return (
    <nav
      role="navigation"
      aria-label={t("table.pagination")}
      className={cn("mx-auto flex w-full justify-center", className)}
      {...props}
    />
  );
};
Pagination.displayName = "Pagination";

const PaginationContent = React.forwardRef<HTMLUListElement, React.ComponentProps<"ul">>(
  ({ className, ...props }, ref) => (
    <ul ref={ref} className={cn("flex flex-row items-center gap-1", className)} {...props} />
  ),
);
PaginationContent.displayName = "PaginationContent";

const PaginationItem = React.forwardRef<HTMLLIElement, React.ComponentProps<"li">>(
  ({ className, ...props }, ref) => <li ref={ref} className={cn("", className)} {...props} />,
);
PaginationItem.displayName = "PaginationItem";

export interface PaginationLinkProps
  extends React.ComponentProps<"button">,
    Pick<ButtonProps, "size"> {
  isActive?: boolean;
}

const PaginationLink = ({
  className,
  isActive,
  size = "icon",
  disabled,
  ...props
}: PaginationLinkProps) => (
  <button
    type="button"
    aria-current={isActive ? "page" : undefined}
    disabled={disabled}
    className={cn(
      buttonVariants({
        variant: isActive ? "outline" : "ghost",
        size,
      }),
      isActive && "cursor-default border-border-strong bg-card text-foreground font-semibold shadow-sm",
      disabled && "pointer-events-none opacity-40 cursor-not-allowed",
      className,
    )}
    {...props}
  />
);
PaginationLink.displayName = "PaginationLink";

export type PaginationButtonProps = React.ComponentProps<typeof PaginationLink>;

const PaginationPrevious = ({
  className,
  disabled,
  ...props
}: PaginationButtonProps) => {
  const { t } = useTranslation();
  return (
    <PaginationLink
      aria-label={t("table.previousPageAria")}
      size="default"
      disabled={disabled}
      className={cn("gap-1 pl-2.5", className)}
      {...props}
    >
      <ChevronLeft className="h-4 w-4" />
      <span>{t("table.previous")}</span>
    </PaginationLink>
  );
};
PaginationPrevious.displayName = "PaginationPrevious";

const PaginationNext = ({
  className,
  disabled,
  ...props
}: PaginationButtonProps) => {
  const { t } = useTranslation();
  return (
    <PaginationLink
      aria-label={t("table.nextPageAria")}
      size="default"
      disabled={disabled}
      className={cn("gap-1 pr-2.5", className)}
      {...props}
    >
      <span>{t("table.next")}</span>
      <ChevronRight className="h-4 w-4" />
    </PaginationLink>
  );
};
PaginationNext.displayName = "PaginationNext";

const PaginationEllipsis = ({ className, ...props }: React.ComponentProps<"span">) => {
  const { t } = useTranslation();
  return (
    <span
      aria-hidden
      className={cn("flex h-8 w-8 items-center justify-center text-muted-foreground", className)}
      {...props}
    >
      <MoreHorizontal className="h-4 w-4" />
      <span className="sr-only">{t("table.morePages")}</span>
    </span>
  );
};
PaginationEllipsis.displayName = "PaginationEllipsis";

export interface PaginationBarProps {
  currentPage: number;
  totalPages: number;
  onPageChange: (page: number) => void;
  totalRecords?: number;
  pageSize?: number;
  disabled?: boolean;
  className?: string;
  showRecordCount?: boolean;
}

export function PaginationBar({
  currentPage,
  totalPages,
  onPageChange,
  totalRecords,
  pageSize,
  disabled = false,
  className,
  showRecordCount = true,
}: PaginationBarProps) {
  const { t, i18n } = useTranslation();
  if (totalPages <= 1 && (!totalRecords || totalRecords <= 0)) {
    return null;
  }

  // Always show the first/last page and a five-page window around the current page.
  const getPageNumbers = () => {
    const pages: (number | "ellipsis")[] = [];
    const safeCurrentPage = Math.min(Math.max(1, currentPage), totalPages);
    if (totalPages <= 7) {
      for (let i = 1; i <= totalPages; i++) pages.push(i);
    } else {
      const start = Math.max(1, Math.min(safeCurrentPage - 2, totalPages - 4));
      const end = Math.min(totalPages, start + 4);
      if (start > 1) pages.push(1);
      if (start > 2) pages.push("ellipsis");
      for (let page = start; page <= end; page++) pages.push(page);
      if (end < totalPages - 1) pages.push("ellipsis");
      if (end < totalPages) pages.push(totalPages);
    }
    return pages;
  };

  const pages = getPageNumbers();

  const recordStart = totalRecords !== undefined && pageSize ? (totalRecords === 0 ? 0 : (currentPage - 1) * pageSize + 1) : undefined;
  const recordEnd = totalRecords !== undefined && pageSize ? Math.min(currentPage * pageSize, totalRecords) : undefined;

  return (
    <div
      className={cn(
        "flex flex-wrap items-center justify-between gap-3 px-4 py-3 text-xs text-muted-foreground",
        className,
      )}
    >
      {showRecordCount && totalRecords !== undefined && recordStart !== undefined && (
        <div className="num font-medium">
          {t("table.showingRange", {
            from: formatLocalizedNumber(recordStart, undefined, i18n.language),
            to: formatLocalizedNumber(recordEnd ?? 0, undefined, i18n.language),
            total: formatLocalizedNumber(totalRecords, undefined, i18n.language),
          })}
        </div>
      )}

      <Pagination className="mx-0 w-auto">
        <PaginationContent>
          <PaginationItem>
            <PaginationPrevious
              onClick={() => onPageChange(currentPage - 1)}
              disabled={disabled || currentPage <= 1}
            />
          </PaginationItem>

          {pages.map((p, idx) => {
            if (p === "ellipsis") {
              return (
                <PaginationItem key={`ellipsis-${idx}`}>
                  <PaginationEllipsis />
                </PaginationItem>
              );
            }
            return (
              <PaginationItem key={p}>
                <PaginationLink
                  isActive={p === currentPage}
                  disabled={disabled}
                  onClick={() => onPageChange(p)}
                >
                  {p}
                </PaginationLink>
              </PaginationItem>
            );
          })}

          <PaginationItem>
            <PaginationNext
              onClick={() => onPageChange(currentPage + 1)}
              disabled={disabled || currentPage >= totalPages || totalPages === 0}
            />
          </PaginationItem>
        </PaginationContent>
      </Pagination>
    </div>
  );
}

export {
  Pagination,
  PaginationContent,
  PaginationItem,
  PaginationLink,
  PaginationPrevious,
  PaginationNext,
  PaginationEllipsis,
};
