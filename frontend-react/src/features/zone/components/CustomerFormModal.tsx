import { useState, type FormEvent } from "react";
import { Loader2 } from "lucide-react";
import {
  Button,
  Input,
  Label,
  Modal,
} from "../../../shared/components";
import type { ZoneCustomerRow } from "../types/user";

export interface CustomerFormValues {
  fullName: string;
  email: string;
  phone: string;
}

export type CustomerFormErrors = Partial<Record<keyof CustomerFormValues, string>>;

export interface CustomerFormModalProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  mode: "add" | "edit";
  zoneName?: string;
  initialCustomer?: ZoneCustomerRow | null;
  submitting?: boolean;
  serverFormError?: string | null;
  serverErrors?: CustomerFormErrors;
  onClearServerError?: (field?: keyof CustomerFormValues) => void;
  onValidatedSubmit: (mode: "add" | "edit", values: CustomerFormValues) => void;
}

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

function getInitialValues(
  mode: "add" | "edit",
  initialCustomer?: ZoneCustomerRow | null,
): CustomerFormValues {
  if (mode === "edit" && initialCustomer) {
    return {
      fullName: initialCustomer.fullName,
      email: initialCustomer.email,
      phone: initialCustomer.phone || "",
    };
  }

  return {
    fullName: "",
    email: "",
    phone: "",
  };
}

export function CustomerFormModal({
  open,
  onOpenChange,
  mode,
  zoneName,
  initialCustomer,
  submitting = false,
  serverFormError = null,
  serverErrors,
  onClearServerError,
  onValidatedSubmit,
}: CustomerFormModalProps) {
  const title = mode === "add" ? "Add Customer" : "Edit Customer";
  const description =
    mode === "add"
      ? `Provision a new customer account in ${zoneName ? `${zoneName} Zone` : "your assigned zone"}.`
      : `Update profile details for ${initialCustomer?.fullName ?? "this customer"}.`;

  const formKey = `${mode}-${initialCustomer?.userId ?? "new"}-${open ? "open" : "closed"}`;

  return (
    <Modal
      open={open}
      onOpenChange={(next) => {
        if (!submitting) onOpenChange(next);
      }}
      title={title}
      description={description}
      size="md"
    >
      {open && (
        <CustomerFormContent
          key={formKey}
          mode={mode}
          initialCustomer={initialCustomer}
          submitting={submitting}
          serverFormError={serverFormError}
          serverErrors={serverErrors}
          onClearServerError={onClearServerError}
          onCancel={() => {
            if (!submitting) onOpenChange(false);
          }}
          onValidatedSubmit={onValidatedSubmit}
        />
      )}
    </Modal>
  );
}

interface CustomerFormContentProps {
  mode: "add" | "edit";
  initialCustomer?: ZoneCustomerRow | null;
  submitting: boolean;
  serverFormError: string | null;
  serverErrors?: CustomerFormErrors;
  onClearServerError?: (field?: keyof CustomerFormValues) => void;
  onCancel: () => void;
  onValidatedSubmit: (mode: "add" | "edit", values: CustomerFormValues) => void;
}

function CustomerFormContent({
  mode,
  initialCustomer,
  submitting,
  serverFormError,
  serverErrors,
  onClearServerError,
  onCancel,
  onValidatedSubmit,
}: CustomerFormContentProps) {
  const [values, setValues] = useState<CustomerFormValues>(() =>
    getInitialValues(mode, initialCustomer),
  );
  const [clientErrors, setClientErrors] = useState<CustomerFormErrors>({});

  const updateField = <K extends keyof CustomerFormValues>(
    key: K,
    value: CustomerFormValues[K],
  ) => {
    setValues((prev) => ({ ...prev, [key]: value }));
    if (clientErrors[key]) {
      setClientErrors((prev) => {
        const next = { ...prev };
        delete next[key];
        return next;
      });
    }
    if (serverErrors?.[key] || serverFormError) {
      onClearServerError?.(key);
    }
  };

  const validate = (): CustomerFormErrors => {
    const nextErrors: CustomerFormErrors = {};
    const trimmedName = values.fullName.trim();
    const trimmedEmail = values.email.trim();
    const trimmedPhone = values.phone.trim();

    if (!trimmedName) {
      nextErrors.fullName = "Full name is required.";
    } else if (trimmedName.length < 2 || trimmedName.length > 150) {
      nextErrors.fullName = "Full name must be between 2 and 150 characters.";
    }

    if (mode === "add") {
      if (!trimmedEmail) {
        nextErrors.email = "Email address is required.";
      } else if (trimmedEmail.length > 150) {
        nextErrors.email = "Email address cannot exceed 150 characters.";
      } else if (!EMAIL_PATTERN.test(trimmedEmail)) {
        nextErrors.email = "Please enter a valid email address.";
      }
    }

    if (trimmedPhone.length > 15) {
      nextErrors.phone = "Phone number cannot exceed 15 characters.";
    }

    return nextErrors;
  };

  const handleSubmit = (e: FormEvent) => {
    e.preventDefault();
    if (submitting) return;

    const validationErrors = validate();
    if (Object.keys(validationErrors).length > 0) {
      setClientErrors(validationErrors);
      return;
    }

    onValidatedSubmit(mode, {
      fullName: values.fullName.trim(),
      email: values.email.trim(),
      phone: values.phone.trim(),
    });
  };

  const getFieldError = (key: keyof CustomerFormValues) =>
    clientErrors[key] ?? serverErrors?.[key];

  return (
    <form onSubmit={handleSubmit} noValidate className="space-y-4">
      {serverFormError && (
        <div
          role="alert"
          className="rounded-lg border border-destructive/30 bg-destructive-soft/50 px-3 py-2 text-xs text-destructive"
        >
          {serverFormError}
        </div>
      )}

      <div className="space-y-1.5">
        <Label htmlFor="customer-full-name">Full Name</Label>
        <Input
          id="customer-full-name"
          placeholder="e.g. Aarav Nair"
          value={values.fullName}
          disabled={submitting}
          onChange={(e) => updateField("fullName", e.target.value)}
          error={Boolean(getFieldError("fullName"))}
        />
        {getFieldError("fullName") && (
          <p className="text-xs text-destructive">{getFieldError("fullName")}</p>
        )}
      </div>

      <div className="space-y-1.5">
        <Label htmlFor="customer-email">Email Address</Label>
        <Input
          id="customer-email"
          type="email"
          placeholder="e.g. customer@example.com"
          value={values.email}
          disabled={submitting || mode === "edit"}
          readOnly={mode === "edit"}
          onChange={(e) => updateField("email", e.target.value)}
          error={Boolean(getFieldError("email"))}
        />
        {mode === "edit" && (
          <p className="text-[11px] text-muted-foreground">
            Customer email cannot be changed after account provisioning.
          </p>
        )}
        {getFieldError("email") && (
          <p className="text-xs text-destructive">{getFieldError("email")}</p>
        )}
      </div>

      <div className="space-y-1.5">
        <Label htmlFor="customer-phone">Phone Number (Optional)</Label>
        <Input
          id="customer-phone"
          type="tel"
          placeholder="e.g. +91-9876543210"
          value={values.phone}
          disabled={submitting}
          onChange={(e) => updateField("phone", e.target.value)}
          error={Boolean(getFieldError("phone"))}
        />
        {getFieldError("phone") && (
          <p className="text-xs text-destructive">{getFieldError("phone")}</p>
        )}
      </div>

      {mode === "add" && (
        <p className="rounded-lg border border-border bg-surface px-3 py-2 text-xs text-muted-foreground">
          The account will be provisioned as{" "}
          <span className="font-medium text-foreground">Pending</span> in your
          assigned zone with a secure, expiring single-use setup link sent to
          the customer&apos;s email.
        </p>
      )}

      <div className="flex flex-col-reverse gap-2 pt-2 sm:flex-row sm:justify-end">
        <Button
          type="button"
          variant="outline"
          disabled={submitting}
          onClick={onCancel}
        >
          Cancel
        </Button>
        <Button type="submit" disabled={submitting}>
          {submitting && <Loader2 className="mr-1.5 size-3.5 animate-spin" />}
          {submitting
            ? mode === "add"
              ? "Creating..."
              : "Saving..."
            : mode === "add"
              ? "Add Customer"
              : "Save Changes"}
        </Button>
      </div>
    </form>
  );
}
