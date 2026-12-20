import { Navigate, Route, Routes } from "react-router-dom";
import { useAuth } from "./lib/auth";
import { Shell } from "./components/Shell";
import { Login } from "./pages/Login";
import { FichaEmbebida } from "./pages/FichaEmbebida";
import { RUTAS_PANTALLAS } from "./rutas";

export function App() {
  const { autenticado } = useAuth();

  return (
    <Routes>
      <Route path="/login" element={autenticado ? <Navigate to="/inicio" replace /> : <Login />} />
      {/* Ficha sola, sin menú: la abre la interfaz clásica en un marco. */}
      <Route path="/ficha/:entidad/:id" element={<FichaEmbebida />} />
      {/* El resto, dentro del marco con sus pestañas de trabajo (una dirección desconocida lleva al panel). */}
      <Route path="*" element={autenticado ? <Shell rutas={RUTAS_PANTALLAS} /> : <Navigate to="/login" replace />} />
    </Routes>
  );
}
