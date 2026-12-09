import { RouterProvider } from "react-router-dom";
import router from "./app/routes";
import { AuthProvider } from "./features/auth/context/AuthProvider";
import { Toaster } from "./shared/components/ui/sonner";
import { RealtimeProvider } from "./shared/realtime";
import { ThemeProvider } from "./shared/theme";

function App() {
  return (
    <ThemeProvider>
      <AuthProvider>
        <RealtimeProvider>
          <RouterProvider router={router} />
          <Toaster position="top-right" richColors />
        </RealtimeProvider>
      </AuthProvider>
    </ThemeProvider>
  );
}

export default App;
