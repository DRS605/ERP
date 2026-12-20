import { Navigate, Route, Routes } from "react-router-dom";
import { useAuth } from "./lib/auth";
import { Shell } from "./components/Shell";
import { Login } from "./pages/Login";
import { Inicio } from "./pages/Inicio";
import { Clientes } from "./pages/Clientes";
import { Proveedores } from "./pages/Proveedores";
import { Comerciales } from "./pages/Comerciales";
import { Comisiones } from "./pages/Comisiones";
import { Transportistas } from "./pages/Transportistas";
import { ZonasReparto } from "./pages/ZonasReparto";
import { TiposTercero } from "./pages/TiposTercero";
import { Agricultores } from "./pages/Agricultores";
import { Familias } from "./pages/Familias";
import { Productos } from "./pages/Productos";
import { Tarifas } from "./pages/Tarifas";
import { FormasPago } from "./pages/FormasPago";
import { CentrosCoste } from "./pages/CentrosCoste";
import { Caracteristicas } from "./pages/Caracteristicas";
import { Series } from "./pages/Series";
import { Divisas } from "./pages/Divisas";
import { Usuarios } from "./pages/Usuarios";
import { Roles } from "./pages/Roles";
import { Actividades } from "./pages/Actividades";
import { Facturas } from "./pages/Facturas";
import { Presupuestos } from "./pages/Presupuestos";
import { PedidosVenta } from "./pages/PedidosVenta";
import { Gastos } from "./pages/Gastos";
import { Recepcion } from "./pages/Recepcion";
import { CuentasBancarias } from "./pages/CuentasBancarias";
import { Cobros } from "./pages/Cobros";
import { Pagos } from "./pages/Pagos";
import { Remesas } from "./pages/Remesas";
import { Conciliacion } from "./pages/Conciliacion";
import { PrevisionTesoreria } from "./pages/PrevisionTesoreria";
import { Financiacion } from "./pages/Financiacion";
import { Contabilidad } from "./pages/Contabilidad";
import { Almacenes } from "./pages/Almacenes";
import { Stock } from "./pages/Stock";
import { Recuentos } from "./pages/Recuentos";
import { Caducidades } from "./pages/Caducidades";
import { PedidosCompra } from "./pages/PedidosCompra";
import { SolicitudesCompra } from "./pages/SolicitudesCompra";
import { Aprovisionamiento } from "./pages/Aprovisionamiento";
import { Proyectos } from "./pages/Proyectos";
import { Produccion } from "./pages/Produccion";
import { Personal } from "./pages/Personal";
import { Aprobaciones } from "./pages/Aprobaciones";
import { Inmovilizado } from "./pages/Inmovilizado";
import { Analisis } from "./pages/Analisis";
import { ObjetivosVenta } from "./pages/ObjetivosVenta";
import { Empresa } from "./pages/Empresa";
import { Parametros } from "./pages/Parametros";
import { Modulos } from "./pages/Modulos";
import { Personalizacion } from "./pages/Personalizacion";
import { Integraciones } from "./pages/Integraciones";
import { Auditoria } from "./pages/Auditoria";
import { Implantacion } from "./pages/Implantacion";
import { Avisos } from "./pages/Avisos";
import { FacturasRecurrentes } from "./pages/FacturasRecurrentes";
import { Consolidacion } from "./pages/Consolidacion";
import { Agro } from "./pages/Agro";
import { Informes } from "./pages/Informes";
import { CartasPorte } from "./pages/CartasPorte";
import { TiposIva } from "./pages/TiposIva";
import { FichaEmbebida } from "./pages/FichaEmbebida";

export function App() {
  const { autenticado } = useAuth();

  return (
    <Routes>
      <Route path="/login" element={autenticado ? <Navigate to="/inicio" replace /> : <Login />} />
      {/* Ficha sola, sin menú: la abre la interfaz clásica en un marco. */}
      <Route path="/ficha/:entidad/:id" element={<FichaEmbebida />} />
      <Route element={autenticado ? <Shell /> : <Navigate to="/login" replace />}>
        <Route path="/inicio" element={<Inicio />} />
        <Route path="/clientes" element={<Clientes />} />
        <Route path="/proveedores" element={<Proveedores key="proveedores" />} />
        <Route path="/acreedores" element={<Proveedores key="acreedores" clase="acreedor" />} />
        <Route path="/comerciales" element={<Comerciales />} />
        <Route path="/comisiones" element={<Comisiones />} />
        <Route path="/transportistas" element={<Transportistas />} />
        <Route path="/zonas-reparto" element={<ZonasReparto />} />
        <Route path="/tipos-tercero" element={<TiposTercero />} />
        <Route path="/agricultores" element={<Agricultores />} />
        <Route path="/familias" element={<Familias />} />
        <Route path="/productos" element={<Productos />} />
        <Route path="/tarifas" element={<Tarifas />} />
        <Route path="/formas-pago" element={<FormasPago />} />
        <Route path="/centros-coste" element={<CentrosCoste />} />
        <Route path="/caracteristicas" element={<Caracteristicas />} />
        <Route path="/series" element={<Series />} />
        <Route path="/divisas" element={<Divisas />} />
        <Route path="/usuarios" element={<Usuarios />} />
        <Route path="/roles" element={<Roles />} />
        <Route path="/actividades" element={<Actividades />} />
        <Route path="/facturas" element={<Facturas />} />
        <Route path="/presupuestos" element={<Presupuestos />} />
        <Route path="/pedidos-venta" element={<PedidosVenta />} />
        <Route path="/gastos" element={<Gastos />} />
        <Route path="/recepcion" element={<Recepcion />} />
        <Route path="/cuentas-bancarias" element={<CuentasBancarias />} />
        <Route path="/cobros" element={<Cobros />} />
        <Route path="/pagos" element={<Pagos />} />
        <Route path="/remesas" element={<Remesas />} />
        <Route path="/conciliacion" element={<Conciliacion />} />
        <Route path="/prevision-tesoreria" element={<PrevisionTesoreria />} />
        <Route path="/financiacion" element={<Financiacion />} />
        <Route path="/contabilidad" element={<Contabilidad />} />
        <Route path="/almacenes" element={<Almacenes />} />
        <Route path="/stock" element={<Stock />} />
        <Route path="/recuentos" element={<Recuentos />} />
        <Route path="/caducidades" element={<Caducidades />} />
        <Route path="/pedidos-compra" element={<PedidosCompra />} />
        <Route path="/solicitudes-compra" element={<SolicitudesCompra />} />
        <Route path="/aprovisionamiento" element={<Aprovisionamiento />} />
        <Route path="/proyectos" element={<Proyectos />} />
        <Route path="/produccion" element={<Produccion />} />
        <Route path="/personal" element={<Personal />} />
        <Route path="/aprobaciones" element={<Aprobaciones />} />
        <Route path="/inmovilizado" element={<Inmovilizado />} />
        <Route path="/analisis" element={<Analisis />} />
        <Route path="/objetivos-venta" element={<ObjetivosVenta />} />
        <Route path="/empresa" element={<Empresa />} />
        <Route path="/parametros" element={<Parametros />} />
        <Route path="/modulos" element={<Modulos />} />
        <Route path="/personalizacion" element={<Personalizacion />} />
        <Route path="/integraciones" element={<Integraciones />} />
        <Route path="/auditoria" element={<Auditoria />} />
        <Route path="/implantacion" element={<Implantacion />} />
        <Route path="/avisos" element={<Avisos />} />
        <Route path="/facturas-recurrentes" element={<FacturasRecurrentes />} />
        <Route path="/consolidacion" element={<Consolidacion />} />
        <Route path="/agro" element={<Agro />} />
        <Route path="/informes" element={<Informes />} />
        <Route path="/cartas-porte" element={<CartasPorte />} />
        <Route path="/tipos-iva" element={<TiposIva />} />
      </Route>
      <Route path="*" element={<Navigate to={autenticado ? "/inicio" : "/login"} replace />} />
    </Routes>
  );
}
