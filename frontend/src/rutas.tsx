// Pantallas de la interfaz React. El marco (Shell) las pinta dentro de sus pestañas de trabajo, cada una con su
// propia dirección; las listas con ficha llevan el id opcional (/clientes, /clientes/{id}, /clientes/nuevo).
import { Navigate, type RouteObject } from "react-router-dom";
import { Inicio } from "./pages/Inicio";
import { Clientes } from "./pages/Clientes";
import { Proveedores } from "./pages/Proveedores";
import { Comerciales } from "./pages/Comerciales";
import { Comisiones } from "./pages/Comisiones";
import { RiesgoClientes } from "./pages/RiesgoClientes";
import { ListadoTerceros } from "./pages/ListadoTerceros";
import { Transportistas } from "./pages/Transportistas";
import { ZonasReparto } from "./pages/ZonasReparto";
import { TiposTercero } from "./pages/TiposTercero";
import { CONCEPTOS_COMPRA } from "./lib/cargosDefecto";
import { CargosDefecto } from "./pages/CargosDefecto";
import { EntidadesBancarias } from "./pages/EntidadesBancarias";
import { Agricultores } from "./pages/Agricultores";
import { Familias } from "./pages/Familias";
import { ImportarArticulos } from "./pages/ImportarArticulos";
import { Productos } from "./pages/Productos";
import { Tarifas } from "./pages/Tarifas";
import { UnidadesMedida } from "./pages/UnidadesMedida";
import { Marcas } from "./pages/Marcas";
import { Fabricantes } from "./pages/Fabricantes";
import { CodigosMercancia } from "./pages/CodigosMercancia";
import { MercanciasPeligrosas } from "./pages/MercanciasPeligrosas";
import { FormasPago } from "./pages/FormasPago";
import { CentrosCoste } from "./pages/CentrosCoste";
import { Caracteristicas } from "./pages/Caracteristicas";
import { Series } from "./pages/Series";
import { Verifactu } from "./pages/Verifactu";
import { DevolucionesVenta } from "./pages/DevolucionesVenta";
import { DisenosImpresos } from "./pages/DisenosImpresos";
import { Divisas } from "./pages/Divisas";
import { Usuarios } from "./pages/Usuarios";
import { Roles } from "./pages/Roles";
import { Actividades } from "./pages/Actividades";
import { Facturas } from "./pages/Facturas";
import { Presupuestos } from "./pages/Presupuestos";
import { AlbaranesVenta } from "./pages/AlbaranesVenta";
import { EntregasEnBloque } from "./pages/EntregasEnBloque";
import { FacturacionEnBloque } from "./pages/FacturacionEnBloque";
import { PedidosVenta } from "./pages/PedidosVenta";
import { Recepcion } from "./pages/Recepcion";
import { CuentasBancarias } from "./pages/CuentasBancarias";
import { Cobros } from "./pages/Cobros";
import { MovimientosTesoreria } from "./pages/MovimientosTesoreria";
import { Pagos } from "./pages/Pagos";
import { Remesas } from "./pages/Remesas";
import { RemesasPago } from "./pages/RemesasPago";
import { Efectos } from "./pages/Efectos";
import { Conciliacion } from "./pages/Conciliacion";
import { PrevisionTesoreria } from "./pages/PrevisionTesoreria";
import { Financiacion } from "./pages/Financiacion";
import { Contabilidad } from "./pages/Contabilidad";
import { Almacenes } from "./pages/Almacenes";
import { Stock } from "./pages/Stock";
import { Reservas } from "./pages/Reservas";
import { Recuentos } from "./pages/Recuentos";
import { Caducidades } from "./pages/Caducidades";
import { EntradasSalidasPeriodo, RotacionExistencias, ValoracionExistencias } from "./pages/InformesAlmacen";
import { Lotes } from "./pages/Lotes";
import { AlbaranesCompra } from "./pages/AlbaranesCompra";
import { DevolucionesCompra } from "./pages/DevolucionesCompra";
import { FacturasCompra } from "./pages/FacturasCompra";
import { Importaciones } from "./pages/Importaciones";
import { PedidosCompra } from "./pages/PedidosCompra";
import { PeticionesOferta } from "./pages/PeticionesOferta";
import { SolicitudesCompra } from "./pages/SolicitudesCompra";
import { NivelesDeStock } from "./pages/NivelesDeStock";
import { Reposicion } from "./pages/Reposicion";
import { Proyectos } from "./pages/Proyectos";
import { Produccion } from "./pages/Produccion";
import { Personal } from "./pages/Personal";
import { Aprobaciones } from "./pages/Aprobaciones";
import { ReglasAprobacion } from "./pages/ReglasAprobacion";
import { Inmovilizado } from "./pages/Inmovilizado";
import { Analisis } from "./pages/Analisis";
import { AnalisisCompras, AnalisisVentas } from "./pages/AnalisisVentas";
import { ObjetivosVenta } from "./pages/ObjetivosVenta";
import { Empresa } from "./pages/Empresa";
import { Parametros } from "./pages/Parametros";
import { Modulos } from "./pages/Modulos";
import { Personalizacion } from "./pages/Personalizacion";
import { Integraciones } from "./pages/Integraciones";
import { Auditoria } from "./pages/Auditoria";
import { Implantacion } from "./pages/Implantacion";
import { ImpuestoPlastico } from "./pages/ImpuestoPlastico";
import { IvaImpagados } from "./pages/IvaImpagados";
import { Avisos } from "./pages/Avisos";
import { FacturasRecurrentes } from "./pages/FacturasRecurrentes";
import { Mostrador } from "./pages/Mostrador";
import { Cajas } from "./pages/Cajas";
import { CierrePeriodos } from "./pages/CierrePeriodos";
import { CierresCaja } from "./pages/CierresCaja";
import { Consolidacion } from "./pages/Consolidacion";
import { Agro } from "./pages/Agro";
import { Informes } from "./pages/Informes";
import { PreciosCompra } from "./pages/PreciosCompra";
import { PreciosVenta } from "./pages/PreciosVenta";
import { CambiosPrecio } from "./pages/CambiosPrecio";
import { CodigosBarras } from "./pages/CodigosBarras";
import { Margenes } from "./pages/Margenes";
import { CargosAcreedor } from "./pages/CargosAcreedor";
import { DocumentosPendientes } from "./pages/DocumentosPendientes";
import { PendientesCompra } from "./pages/PendientesCompra";
import { CartasPorte } from "./pages/CartasPorte";
import { TiposIva } from "./pages/TiposIva";
import { DocumentosAlmacen } from "./pages/DocumentosAlmacen";
import { MotivosAlmacen } from "./pages/MotivosAlmacen";
import { MotivosIncidencia } from "./pages/MotivosIncidencia";
import { ReclamacionesVenta } from "./pages/ReclamacionesVenta";
import { ResumenReclamaciones } from "./pages/ResumenReclamaciones";
import { DiferenciasCambio } from "./pages/DiferenciasCambio";
import { MovimientosAlmacen } from "./pages/MovimientosAlmacen";

export const RUTAS_PANTALLAS: RouteObject[] = [
  { path: "/inicio", element: <Inicio /> },
  { path: "/clientes/:id?", element: <Clientes /> },
  { path: "/proveedores/:id?", element: <Proveedores key="proveedores" /> },
  { path: "/acreedores/:id?", element: <Proveedores key="acreedores" clase="acreedor" /> },
  { path: "/comerciales/:id?", element: <Comerciales /> },
  { path: "/comisiones", element: <Comisiones /> },
  { path: "/riesgo-clientes", element: <RiesgoClientes /> },
  { path: "/listado-terceros", element: <ListadoTerceros /> },
  { path: "/transportistas/:id?", element: <Transportistas /> },
  { path: "/zonas-reparto/:id?", element: <ZonasReparto /> },
  { path: "/tipos-tercero/:id?", element: <TiposTercero /> },
  { path: "/cargos-abonos/:id?", element: <CargosDefecto /> },
  { path: "/conceptos-compra/:id?", element: <CargosDefecto key="compra" modulo={CONCEPTOS_COMPRA} /> },
  { path: "/agricultores/:id?", element: <Agricultores /> },
  { path: "/familias/:id?", element: <Familias /> },
  { path: "/productos/:id?", element: <Productos /> },
  { path: "/importar-articulos", element: <ImportarArticulos /> },
  { path: "/unidades-medida/:id?", element: <UnidadesMedida /> },
  { path: "/marcas/:id?", element: <Marcas /> },
  { path: "/fabricantes/:id?", element: <Fabricantes /> },
  { path: "/codigos-mercancia/:id?", element: <CodigosMercancia /> },
  { path: "/mercancias-peligrosas/:id?", element: <MercanciasPeligrosas /> },
  { path: "/tarifas/:id?", element: <Tarifas /> },
  { path: "/formas-pago/:id?", element: <FormasPago /> },
  { path: "/centros-coste", element: <CentrosCoste /> },
  { path: "/caracteristicas/:id?", element: <Caracteristicas /> },
  { path: "/series/:id?", element: <Series /> },
  { path: "/disenos-impresos/:id?", element: <DisenosImpresos /> },
  { path: "/verifactu/:id?", element: <Verifactu /> },
  { path: "/divisas/:id?", element: <Divisas /> },
  { path: "/entidades-bancarias/:id?", element: <EntidadesBancarias /> },
  { path: "/usuarios", element: <Usuarios /> },
  { path: "/roles", element: <Roles /> },
  { path: "/actividades", element: <Actividades /> },
  { path: "/facturas/:id?/:accion?", element: <Facturas /> },
  { path: "/presupuestos/:id?", element: <Presupuestos /> },
  { path: "/pedidos-venta/:id?", element: <PedidosVenta /> },
  { path: "/albaranes/:id?", element: <AlbaranesVenta /> },
  { path: "/devoluciones/:id?", element: <DevolucionesVenta /> },
  { path: "/reclamaciones/:id?", element: <ReclamacionesVenta /> },
  { path: "/resumen-reclamaciones", element: <ResumenReclamaciones /> },
  { path: "/motivos-incidencia", element: <MotivosIncidencia /> },
  { path: "/entregas-bloque", element: <EntregasEnBloque /> },
  { path: "/facturacion-bloque", element: <FacturacionEnBloque /> },
  { path: "/recepcion/:id?", element: <Recepcion /> },
  { path: "/cuentas-bancarias/:id?", element: <CuentasBancarias /> },
  { path: "/cobros/:id?", element: <Cobros /> },
  { path: "/diferencias-cambio", element: <DiferenciasCambio /> },
  { path: "/pagos/:id?", element: <Pagos /> },
  { path: "/movimientos-tesoreria/:id?", element: <MovimientosTesoreria /> },
  { path: "/remesas/:id?", element: <Remesas /> },
  { path: "/remesas-pago/:id?", element: <RemesasPago /> },
  { path: "/efectos/:id?", element: <Efectos /> },
  { path: "/conciliacion", element: <Conciliacion /> },
  { path: "/prevision-tesoreria", element: <PrevisionTesoreria /> },
  { path: "/financiacion", element: <Financiacion /> },
  { path: "/contabilidad", element: <Contabilidad /> },
  { path: "/almacenes/:id?", element: <Almacenes /> },
  { path: "/stock", element: <Stock /> },
  { path: "/reservas", element: <Reservas /> },
  { path: "/documentos-almacen/:id?", element: <DocumentosAlmacen key="documentos" /> },
  { path: "/traspasos/:id?", element: <DocumentosAlmacen key="traspasos" traspasos /> },
  { path: "/movimientos-almacen", element: <MovimientosAlmacen /> },
  { path: "/motivos-almacen", element: <MotivosAlmacen /> },
  { path: "/recuentos/:id?", element: <Recuentos /> },
  { path: "/caducidades", element: <Caducidades /> },
  { path: "/valoracion-existencias", element: <ValoracionExistencias /> },
  { path: "/entradas-salidas", element: <EntradasSalidasPeriodo /> },
  { path: "/rotacion-existencias", element: <RotacionExistencias /> },
  { path: "/lotes/:id?", element: <Lotes /> },
  { path: "/pedidos-compra/:id?", element: <PedidosCompra /> },
  { path: "/albaranes-compra/:id?", element: <AlbaranesCompra /> },
  { path: "/devoluciones-compra/:id?", element: <DevolucionesCompra /> },
  { path: "/facturas-compra/:id?", element: <FacturasCompra /> },
  { path: "/importaciones/:id?", element: <Importaciones /> },
  // La dirección que tenían antes.
  { path: "/gastos", element: <FacturasCompra /> },
  { path: "/precios-compra", element: <PreciosCompra /> },
  { path: "/precios-venta", element: <PreciosVenta /> },
  { path: "/cambios-precio", element: <CambiosPrecio /> },
  { path: "/codigos-barras", element: <CodigosBarras /> },
  { path: "/margenes", element: <Margenes /> },
  { path: "/cargos-acreedor", element: <CargosAcreedor /> },
  { path: "/documentos-pendientes", element: <DocumentosPendientes /> },
  { path: "/pendientes-compra", element: <PendientesCompra /> },
  { path: "/analisis-ventas", element: <AnalisisVentas key="ventas" /> },
  { path: "/analisis-compras", element: <AnalisisCompras key="compras" /> },
  { path: "/impuesto-plastico", element: <ImpuestoPlastico /> },
  { path: "/iva-impagados", element: <IvaImpagados /> },
  { path: "/solicitudes-compra/:id?", element: <SolicitudesCompra /> },
  { path: "/peticiones-oferta/:id?", element: <PeticionesOferta /> },
  { path: "/reposicion", element: <Reposicion /> },
  { path: "/aprovisionamiento", element: <Navigate to="/reposicion" replace /> },
  { path: "/niveles-stock", element: <NivelesDeStock /> },
  { path: "/proyectos", element: <Proyectos /> },
  { path: "/produccion", element: <Produccion /> },
  { path: "/personal", element: <Personal /> },
  { path: "/aprobaciones/:id?", element: <Aprobaciones /> },
  { path: "/reglas-aprobacion/:id?", element: <ReglasAprobacion /> },
  { path: "/inmovilizado", element: <Inmovilizado /> },
  { path: "/analisis", element: <Analisis /> },
  { path: "/objetivos-venta", element: <ObjetivosVenta /> },
  { path: "/empresa", element: <Empresa /> },
  { path: "/parametros", element: <Parametros /> },
  { path: "/cierre-periodos", element: <CierrePeriodos /> },
  { path: "/modulos", element: <Modulos /> },
  { path: "/personalizacion", element: <Personalizacion /> },
  { path: "/integraciones", element: <Integraciones /> },
  { path: "/auditoria", element: <Auditoria /> },
  { path: "/implantacion", element: <Implantacion /> },
  { path: "/avisos", element: <Avisos /> },
  { path: "/facturas-recurrentes/:id?", element: <FacturasRecurrentes /> },
  { path: "/tpv", element: <Mostrador /> },
  { path: "/cajas/:id?", element: <Cajas /> },
  { path: "/cierres-caja/:id?", element: <CierresCaja /> },
  { path: "/consolidacion", element: <Consolidacion /> },
  { path: "/agro", element: <Agro /> },
  { path: "/informes", element: <Informes /> },
  { path: "/cartas-porte/:id?", element: <CartasPorte /> },
  { path: "/tipos-iva", element: <TiposIva /> },
];
