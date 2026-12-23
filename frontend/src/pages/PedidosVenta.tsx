import { useTituloPestana } from "../components/PestanasTrabajo";
import { useCallback, useEffect, useMemo, useState } from "react";
import { DescripcionLinea, type KitDeLinea } from "../components/DescripcionLinea";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { eur, fecha, cantidad, eurPrecio } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { EnLaFactura, FilasAparte, ResumenCargos } from "../components/CargosDocumento";
import { Modal } from "../components/Modal";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { EditorLineasVenta, TotalDocumento, codigoIvaEfectivo, conIvaGeneral, cuerpoLinea, lineaNueva, lineasPorCalcular, lineasUtiles, type LineaVenta, type ProductoOpcion } from "../components/EditorLineasVenta";
import { useCargosDeSiempre, useCargosDocumento, vanAparte, type CargoDeLinea, type CargoVenta } from "../lib/cargosVenta";
import { hoyIso } from "../lib/hoy";
import { useImpuestos } from "../lib/impuestos";
import { RutaFicha, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Cliente } from "../lib/tipos";

interface LineaDet {
  id: string;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  porcentajeDescuento?: number;
  codigoIva: string;
  base: number;
  cantidadServida: number;
  cantidadFacturada: number;
  pendienteServir: number;
  kit?: KitDeLinea | null; referenciaCliente?: string | null; cargos?: CargoDeLinea[];
}
interface Pedido {
  id: string;
  estado: string;
  numeroCompleto: string;
  clienteId: string;
  clienteNombre: string;
  fecha: string;
  /** El día en que el cliente lo quiere. */
  fechaEntrega?: string | null;
  /** El número que le ha puesto el cliente. */
  referencia?: string | null;
  facturaId: string | null;
  total: number;
  servidoCompleto: boolean;
  lineas: LineaDet[];
  cargos?: CargoVenta[];
  /** Si hay algo por facturar: lo entregado sin facturar o, si no hay albaranes, el pedido entero. */
  hayQueFacturar?: boolean;
  /** El impuesto de los envases de plástico que se añadirá en la factura. */
  mencionPlastico?: string | null;
}

/** «Servido» es que está en curso: se dice si aún falta algo. */
export function nombreEstadoPedido(p: { estado: string; servidoCompleto: boolean; lineas: Pick<LineaDet, "cantidadServida">[] }) {
  if (p.estado !== "Servido" || p.servidoCompleto) return p.estado;
  return p.lineas.some((l) => l.cantidadServida > 0) ? "Servido en parte" : "Facturado en parte";
}
/** Queda algo que entregar y el pedido sigue en pie. */
const porEntregar = (p: Pedido) => p.estado !== "Cancelado" && p.estado !== "Facturado" && p.lineas.some((l) => l.pendienteServir > 0);
function estadoPill(p: Parameters<typeof nombreEstadoPedido>[0]) {
  const nombre = nombreEstadoPedido(p);
  return <span className={`pill ${nombre === "Facturado" || nombre === "Servido" ? "ok" : nombre === "Cancelado" ? "err" : "warn"}`}>{nombre}</span>;
}

/** El día en que el cliente lo quiere. Se guarda al salir del campo. */
function FechaEntrega({ pedido, onCambiada }: { pedido: Pedido; onCambiada: (dia: string | null) => void }) {
  const toast = useToast();
  const [dia, setDia] = useState(pedido.fechaEntrega ?? "");
  async function guardar() {
    if (dia === (pedido.fechaEntrega ?? "")) return;
    try {
      const { fechaEntrega = null } = await api.put<Pedido>(`/pedidos-venta/${pedido.id}/fecha-entrega`, { fecha: dia || null });
      onCambiada(fechaEntrega);
      toast(fechaEntrega ? `Para entregar el ${fecha(fechaEntrega)}.` : "El pedido se queda sin fecha de entrega.", "ok");
    } catch (e) {
      setDia(pedido.fechaEntrega ?? "");
      toast(e instanceof Error ? e.message : "No se pudo cambiar la fecha.", "err");
    }
  }
  return <div className="campo entrega-pedido"><label htmlFor="pv_entrega">Fecha de entrega</label><input id="pv_entrega" type="date" min={pedido.fecha} value={dia} onChange={(e) => setDia(e.target.value)} onBlur={() => void guardar()} /></div>;
}

/** El número de pedido que da el cliente: sale en sus albaranes y en sus facturas. Se guarda al salir del campo. */
function SuNumero({ pedido, onCambiado }: { pedido: Pedido; onCambiado: (referencia: string | null) => void }) {
  const toast = useToast();
  const [texto, setTexto] = useState(pedido.referencia ?? "");
  async function guardar() {
    if (texto.trim() === (pedido.referencia ?? "")) return;
    try {
      const { referencia = null } = await api.put<Pedido>(`/pedidos-venta/${pedido.id}/referencia`, { referencia: texto.trim() || null });
      onCambiado(referencia);
      toast(referencia ? `Su pedido es el ${referencia}.` : "El pedido se queda sin el número del cliente.", "ok");
    } catch (e) {
      setTexto(pedido.referencia ?? "");
      toast(e instanceof Error ? e.message : "No se pudo cambiar el número.", "err");
    }
  }
  return <div className="campo"><label htmlFor="pv_suyo">Su número de pedido</label><input id="pv_suyo" maxLength={60} value={texto} onChange={(e) => setTexto(e.target.value)} onBlur={() => void guardar()} /></div>;
}

export function PedidosVenta() {
  const toast = useToast();
  const riesgo = useControlRiesgo();
  const ir = useIr();
  const [lista, setLista] = useState<Pedido[] | null>(null);
  const [error, setError] = useState("");
  const [detalle, setDetalle] = useState<Pedido | null>(null);
  const [creando, setCreando] = useState(false);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [productos, setProductos] = useState<ProductoOpcion[]>([]);
  const [clienteId, setClienteId] = useState("");
  const [entrega, setEntrega] = useState("");
  const [suNumero, setSuNumero] = useState("");
  const { impuestos, general } = useImpuestos(creando);
  const [lineas, setLineas] = useState<LineaVenta[]>([lineaNueva(general)]);
  useEffect(() => setLineas((ls) => conIvaGeneral(ls, general)), [general]);
  // El régimen de IVA del cliente (intracomunitario, exportación…) fija el IVA de las líneas sujetas.
  const tiposIva = useTiposIvaEmpresa(creando);
  const ivaRegimen = useMemo(() => ivaDelRegimen(clientes.find((c) => c.id === clienteId)?.regimenIva, tiposIva), [clientes, clienteId, tiposIva]);

  const cargos = useCargosDocumento({ clienteId: creando ? clienteId : "", lineas: lineasPorCalcular(lineas, impuestos, ivaRegimen) });

  const cargar = useCallback(() => {
    api.get<Pedido[]>("/pedidos-venta").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setClienteId("");
    setEntrega("");
    setSuNumero("");
    setLineas([lineaNueva(general)]);
    cargos.empezar();
    api.get<Cliente[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<ProductoOpcion[]>("/productos").then(setProductos).catch(() => setProductos([]));
    setCreando(true);
  }
  async function crear() {
    if (!clienteId) { toast("Selecciona un cliente.", "err"); return; }
    const utiles = lineasUtiles(lineas);
    if (!utiles.length) { toast("Añade al menos una línea.", "err"); return; }
    await api.post("/pedidos-venta", {
      clienteId,
      fechaEntrega: entrega || null,
      referencia: suNumero.trim() || null,
      lineas: utiles.map((l) => cuerpoLinea(l, codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen))),
      ...cargos.cuerpo(),
    });
    setCreando(false);
    toast("Pedido creado.", "ok");
    cargar();
  }
  async function abrir(p: { id: string }) {
    try {
      setDetalle(await api.get<Pedido>(`/pedidos-venta/${p.id}`));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo abrir.");
    }
  }
  async function accion(verbo: string, ok: string) {
    if (!detalle) return;
    const id = detalle.id;
    try {
      // Confirmar y facturar pasan por el control de riesgo del cliente.
      await riesgo.ejecutar(
        (cabeceras) => api.post(`/pedidos-venta/${id}/${verbo}`, {}, cabeceras),
        () => {
          setDetalle(null);
          toast(ok, "ok");
          cargar();
        },
      );
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo completar la acción.", "err");
    }
  }

  const columnas: Columna<Pedido>[] = [
    { clave: "num", titulo: "Número", render: (p) => <strong className="mono">{p.numeroCompleto}</strong> },
    { clave: "cliente", titulo: "Cliente", render: (p) => p.clienteNombre },
    { clave: "suyo", titulo: "Su pedido", valor: (p) => p.referencia ?? "", render: (p) => p.referencia },
    { clave: "fecha", titulo: "Fecha", render: (p) => fecha(p.fecha) },
    { clave: "entrega", titulo: "Entrega", valor: (p) => p.fechaEntrega ?? "", render: (p) => p.fechaEntrega && <span className={porEntregar(p) && p.fechaEntrega < hoyIso() ? "mal" : undefined}>{fecha(p.fechaEntrega)}</span> },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: nombreEstadoPedido, render: estadoPill },
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (p) => <strong>{eur(p.total)}</strong> },
  ];

  const abierto = detalle && detalle.estado !== "Cancelado" && detalle.estado !== "Facturado";
  const deSiempre = useCargosDeSiempre(abierto ? detalle.clienteId : "");
  const hayDescuentos = !!detalle?.lineas.some((l) => l.porcentajeDescuento);
  const porServir = !!detalle && (detalle.estado === "Confirmado" || detalle.estado === "Servido") && porEntregar(detalle);
  const conEntregas = !!detalle && detalle.lineas.some((l) => l.cantidadServida > 0);

  useTituloPestana(detalle ? `Pedido ${detalle.numeroCompleto}` : "");
  return (
    <div>
      <RutaFicha base="/pedidos-venta" abierta={detalle?.id ?? null} alCambiarRuta={(id) => (!id ? setDetalle(null) : id === "nuevo" ? abrirNuevo() : id !== detalle?.id && void abrir({ id }))} />
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Pedidos de venta</h1>
        <div className="acciones-lista">
          {ir && sesion.tienePermiso("factura.emitir") && <button type="button" className="btn small secondary" onClick={() => ir("/entregas-bloque")}>Entregar en bloque</button>}
          <button className="btn small" onClick={abrirNuevo}>+ Nuevo pedido</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div className="tarjeta-lista">
          <DataTable nombres={["pedido", "pedidos"]} exportarComo="pedidos-venta" columnas={columnas} filas={lista} claveFila={(p) => p.id} onFila={abrir} vacio="Aún no hay pedidos de venta." />
        </div>
      )}

      {detalle && (
        <Modal titulo={`Pedido ${detalle.numeroCompleto}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: 8 }}>
            <div><div className="muted" style={{ fontSize: 12 }}>Cliente</div><strong>{detalle.clienteNombre}</strong></div>
            <div style={{ textAlign: "right" }}><div className="muted" style={{ fontSize: 12 }}>Fecha</div><strong>{fecha(detalle.fecha)}</strong><div style={{ marginTop: 4 }}>{estadoPill(detalle)}</div></div>
          </div>
          <div className="datos-pedido">
            {abierto && sesion.tienePermiso("factura.emitir")
              ? <SuNumero key={detalle.id} pedido={detalle} onCambiado={(referencia) => { setDetalle((d) => d && { ...d, referencia }); cargar(); }} />
              : detalle.referencia && <p className="muted">Su pedido {detalle.referencia}</p>}
            {porEntregar(detalle) && sesion.tienePermiso("factura.emitir")
              ? <FechaEntrega key={detalle.id} pedido={detalle} onCambiada={(dia) => { setDetalle((d) => d && { ...d, fechaEntrega: dia }); cargar(); }} />
              : detalle.fechaEntrega && <p className="muted">Para entregar el {fecha(detalle.fechaEntrega)}</p>}
          </div>
          <table style={{ width: "100%", borderCollapse: "collapse", marginTop: 16, fontSize: 13 }}>
            <thead><tr>
              <th style={{ textAlign: "left", padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Descripción</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Cant.</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Servido</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Facturado</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Precio</th>
              {hayDescuentos && <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Dto.</th>}
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Base</th>
            </tr></thead>
            <tbody>
              {detalle.lineas.map((l) => (
                <tr key={l.id} style={{ borderBottom: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 6px" }}><DescripcionLinea linea={l} /></td>
                  <td className="num" style={{ padding: "8px 6px" }}>{cantidad(l.cantidad)}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{cantidad(l.cantidadServida)}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{cantidad(l.cantidadFacturada)}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{eurPrecio(l.precioUnitario, 6)}</td>
                  {hayDescuentos && <td className="num" style={{ padding: "8px 6px" }}>{l.porcentajeDescuento ? `${cantidad(l.porcentajeDescuento)} %` : ""}</td>}
                  <td className="num" style={{ padding: "8px 6px" }}>{eur(l.base)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <div className="totales-documento">
            <FilasAparte cargos={detalle.cargos} neto={detalle.lineas.reduce((t, l) => t + l.base, 0)} />
            <TotalDocumento etiqueta="Total" valor={eur(detalle.total)} fuerte />
          </div>
          <ResumenCargos cargos={detalle.cargos} />
          <EnLaFactura cargos={vanAparte(deSiempre)} />
          {detalle.mencionPlastico && <p className="mencion-documento">{detalle.mencionPlastico}</p>}
          <TrazaDocumento tipo="Pedido" id={detalle.id} />
          {abierto && (
            <div style={{ display: "flex", gap: 8, marginTop: 18, justifyContent: "flex-end", flexWrap: "wrap" }}>
              <button className="btn small secondary" onClick={() => accion("cancelar", "Pedido cancelado.")} style={{ color: "var(--neg)" }}>Cancelar pedido</button>
              {detalle.estado === "Borrador" && <button className="btn small secondary" onClick={() => accion("confirmar", "Pedido confirmado.")}>Confirmar</button>}
              {ir && porServir && sesion.tienePermiso("factura.emitir") && (
                <button className="btn small secondary" onClick={() => ir(`/albaranes/nuevo?pedido=${detalle.id}`)}>{conEntregas ? "Entregar lo que falta" : "Entregar"}</button>
              )}
              {detalle.hayQueFacturar && (
                <button className="btn small" onClick={() => accion("facturar", conEntregas ? "Facturado lo entregado." : "Pedido facturado.")}>
                  {conEntregas ? "Facturar lo entregado" : "Facturar"}
                </button>
              )}
            </div>
          )}
        </Modal>
      )}

      {creando && (
        <Modal ancho={780} titulo="Nuevo pedido de venta" onGuardar={crear} onCerrar={() => setCreando(false)} textoGuardar="Crear pedido">
          <label htmlFor="pv_cliente">Cliente</label>
          <select id="pv_cliente" value={clienteId} onChange={(e) => setClienteId(e.target.value)}>
            <option value="">— Selecciona un cliente —</option>
            {clientes.map((c) => (<option key={c.id} value={c.id} disabled={!!c.esPotencial}>{c.esPotencial ? `${c.nombre} (potencial: solo presupuestos)` : c.nombre}</option>))}
          </select>
          <div className="datos-pedido">
            <div className="campo"><label htmlFor="pv_numero">Su número de pedido</label><input id="pv_numero" maxLength={60} value={suNumero} onChange={(e) => setSuNumero(e.target.value)} /></div>
            <div className="campo entrega-pedido"><label htmlFor="pv_para">Fecha de entrega</label><input id="pv_para" type="date" min={hoyIso()} value={entrega} onChange={(e) => setEntrega(e.target.value)} /></div>
          </div>
          <EditorLineasVenta value={lineas} onChange={setLineas} productos={productos} impuestos={impuestos} clienteId={clienteId} ivaRegimen={ivaRegimen} oferta cargos={cargos} />
        </Modal>
      )}
      {riesgo.dialogo}
    </div>
  );
}
