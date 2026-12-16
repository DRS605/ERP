import { Navigate, Route, Routes } from "react-router-dom";
import { useAuth } from "./lib/auth";
import { Shell } from "./components/Shell";
import { Login } from "./pages/Login";
import { Inicio } from "./pages/Inicio";
import { Clientes } from "./pages/Clientes";
import { Familias } from "./pages/Familias";
import { Productos } from "./pages/Productos";
import { Tarifas } from "./pages/Tarifas";
import { Actividades } from "./pages/Actividades";
import { Facturas } from "./pages/Facturas";
import { CartasPorte } from "./pages/CartasPorte";
import { TiposIva } from "./pages/TiposIva";

export function App() {
  const { autenticado } = useAuth();

  return (
    <Routes>
      <Route path="/login" element={autenticado ? <Navigate to="/inicio" replace /> : <Login />} />
      <Route element={autenticado ? <Shell /> : <Navigate to="/login" replace />}>
        <Route path="/inicio" element={<Inicio />} />
        <Route path="/clientes" element={<Clientes />} />
        <Route path="/familias" element={<Familias />} />
        <Route path="/productos" element={<Productos />} />
        <Route path="/tarifas" element={<Tarifas />} />
        <Route path="/actividades" element={<Actividades />} />
        <Route path="/facturas" element={<Facturas />} />
        <Route path="/cartas-porte" element={<CartasPorte />} />
        <Route path="/tipos-iva" element={<TiposIva />} />
      </Route>
      <Route path="*" element={<Navigate to={autenticado ? "/inicio" : "/login"} replace />} />
    </Routes>
  );
}
