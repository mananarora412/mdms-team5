import React, { useState } from "react";
import { Link } from "react-router-dom";
import { CheckCircle2, KeyRound } from "lucide-react";
import { BrandMark } from "../../../shared/layout/BrandMark";
import { Button } from "../../../shared/components/ui/button";
import { PasswordInput } from "../../../shared/components/ui/password-input";
import { Label } from "../../../shared/components/ui/label";
import { ROUTES } from "../../../app/routePaths";

export default function ResetPasswordPage() {

  const [password, setPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [errors, setErrors] = useState<{ password?: string; confirmPassword?: string }>({});
  const [submitted, setSubmitted] = useState(false);
  const [isSuccess, setIsSuccess] = useState(false);

  const validate = () => {
    const newErrors: { password?: string; confirmPassword?: string } = {};

    if (!password) {
      newErrors.password = "New password is required.";
    } else if (password.length < 8) {
      newErrors.password = "Password must be at least 8 characters long.";
    }

    if (!confirmPassword) {
      newErrors.confirmPassword = "Confirm password is required.";
    } else if (password !== confirmPassword) {
      newErrors.confirmPassword = "Passwords do not match.";
    }

    setErrors(newErrors);
    return Object.keys(newErrors).length === 0;
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitted(true);

    if (validate()) {
      setIsSuccess(true);
    }
  };

  return (
    <div className="flex min-h-screen items-center justify-center bg-background px-4 py-12">
      <div className="w-full max-w-[420px] space-y-6">
        <div className="flex flex-col items-center text-center">
          <div className="mb-3 flex items-center gap-2">
            <BrandMark className="size-8" />
            <span className="text-xl font-bold tracking-tight text-foreground">MDMS</span>
          </div>
          <span className="eyebrow">Account Security</span>
        </div>

        <div className="rounded-2xl border border-border bg-card p-6 shadow-card sm:p-7">
          {!isSuccess ? (
            <div>
              <div className="text-center mb-5">
                <div className="mx-auto mb-3 flex size-12 items-center justify-center rounded-xl border border-primary/20 bg-primary/10 text-primary shadow-sm">
                  <KeyRound className="size-6" />
                </div>
                <h1 className="text-xl font-bold tracking-tight text-foreground">Set new password</h1>
                <p className="mt-1 text-xs text-muted-foreground">
                  Create a secure password for your account.
                </p>
              </div>

              <form onSubmit={handleSubmit} noValidate className="space-y-4">
                <div className="space-y-1.5">
                  <Label htmlFor="reset-new-password">New Password</Label>
                  <PasswordInput
                    id="reset-new-password"
                    placeholder="At least 8 characters"
                    value={password}
                    error={Boolean(errors.password)}
                    onChange={(e) => {
                      setPassword(e.target.value);
                      if (submitted) {
                        setErrors((prev) => ({ ...prev, password: undefined }));
                      }
                    }}
                  />
                  {errors.password && (
                    <p className="text-[12px] font-medium text-destructive">{errors.password}</p>
                  )}
                </div>

                <div className="space-y-1.5">
                  <Label htmlFor="reset-confirm-password">Confirm Password</Label>
                  <PasswordInput
                    id="reset-confirm-password"
                    placeholder="Re-enter your password"
                    value={confirmPassword}
                    error={Boolean(errors.confirmPassword)}
                    onChange={(e) => {
                      setConfirmPassword(e.target.value);
                      if (submitted) {
                        setErrors((prev) => ({ ...prev, confirmPassword: undefined }));
                      }
                    }}
                  />
                  {errors.confirmPassword && (
                    <p className="text-[12px] font-medium text-destructive">{errors.confirmPassword}</p>
                  )}
                </div>

                <div className="rounded-lg bg-surface p-3 text-[11.5px] text-muted-foreground space-y-1">
                  <p className="font-medium text-foreground">Password requirements:</p>
                  <ul className="list-disc pl-4 space-y-0.5">
                    <li>Minimum 8 characters</li>
                    <li>Must match confirm password</li>
                  </ul>
                </div>

                <Button type="submit" className="w-full">
                  Update password
                </Button>
              </form>
            </div>
          ) : (
            <div className="text-center animate-rise space-y-4">
              <div className="mx-auto flex size-12 items-center justify-center rounded-xl border border-success/20 bg-success/10 text-success shadow-sm">
                <CheckCircle2 className="size-6" />
              </div>
              <h1 className="text-xl font-bold tracking-tight text-foreground">Password updated</h1>
              <p className="text-xs text-muted-foreground leading-relaxed">
                Your password has been successfully reset. You can now use your new password to sign in to MDMS.
              </p>

              <div className="pt-2">
                <Button asChild className="w-full">
                  <Link to={ROUTES.LOGIN}>
                    Back to Login
                  </Link>
                </Button>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
