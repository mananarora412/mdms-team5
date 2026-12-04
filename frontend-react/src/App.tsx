import { RouterProvider } from "react-router-dom";
import router from "./app/routes";
import { AuthProvider } from "./features/auth/context/AuthProvider";
import { Toaster } from "./shared/components/ui/sonner";
import { ThemeProvider } from "./shared/theme";

function App() {
  return (
    <ThemeProvider>
      <AuthProvider>
        <RouterProvider router={router} />
        <Toaster position="top-right" richColors />
      </AuthProvider>
    </ThemeProvider>
  );
}

export default App;
