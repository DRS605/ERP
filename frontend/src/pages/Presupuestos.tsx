import { useCallback, useEffect, useMemo, useState } from "react";
import { DescripcionLinea, type KitDeLinea } from "../components/DescripcionLinea";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha, cantidad, eurPrecio } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { EditorLineasVenta, TotalDocumento, codigoIvaEfectivo, conIvaGeneral, cuerpoLinea, lineaGuardada, lineaNueva, lineasUtiles, type LineaVenta, type ProductoOpcion } from "../components/EditorLineasVenta";
import { etiquetaCorta, nombreImpuesto, useImpuestos } from "../lib/impuestos";
import { ivaDelRegimen, useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Cliente } from "../lib/tipos";

interface Resumen {
  id: string;
  numeroCompleto: string;
  fecha: string;
  validez: string;
  clienteNombre: string;
  total: number;
  estado: string;
  facturaId: string | null;
  pedidoVentaId?: string | null;
}
interface LineaDet {
  productoId?: string | null;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  porcentajeDescuento: number;
  codigoIva: string;
  porcentajeIva: number;
  base: number;
  kit?: KitDeLinea | null; referenciaCliente?: string | null;
}
interface Detalle {
  id: string;
  numeroCompleto: string;
  clienteId: string;
  clienteNombre: string;
  fecha: string;
  validez: string;
  estado: string;
  baseImponible: number;
  cuotaIva: number;
  total: number;
  facturaId: string | null;
  pedidoVentaId?: string | null;
  lineas: LineaDet[];
  /** El impuesto de los envases de plástico que se añadirá en la factura. */
  mencionPlastico?: string | null;
}

/** Días que van de una fecha a otra. */
const diasEntre = (desde: string, hasta: string) => Math.max(0, Math.round((Date.parse(hasta) - Date.parse(desde)) / 86_400_000));

/** Aceptado significa convertido: en pedido de venta o en factura (solo una vez). */
function estadoPill(e: string, pedidoVentaId?: string | null) {
  const t = e === "Aceptado" || e === "Facturado" ? "ok" : e === "Rechazado" ? "err" : "warn";
  const texto = e === "Aceptado" ? (pedidoVentaId ? "En pedido" : "Facturado") : e;
  return <span className={`pill ${t}`}>{texto}</span>;
}

export function Presupuestos() {
  const toast = useToast();
  const [lista, setLista] = useState<Resumen[] | null>(null);
  const [error, setError] = useState("");
  const [detalle, setDetalle] = useState<Detalle | null>(null);
  /** El que se está escribiendo: uno nuevo o el que se cambia. */
  const [editando, setEditando] = useState<"nuevo" | Detalle | null>(null);
  const creando = editando !== null;
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [productos, setProductos] = useState<ProductoOpcion[]>([]);
  const [clienteId, setClienteId] = useState("");
  const [diasValidez, setDiasValidez] = useState("30");
  const { impuestos, general } = useImpuestos(creando);
  const [lineas, setLineas] = useState<LineaVenta[]>([lineaNueva(general)]);
  useEffect(() => setLineas((ls) => conIvaGeneral(ls, general)), [general]);
  // El régimen de IVA del cliente (intracomunitario, exportación…) fija el IVA de las líneas sujetas.
  const tiposIva = useTiposIvaEmpresa(creando);
  const ivaRegimen = useMemo(() => ivaDelRegimen(clientes.find((c) => c.id === clienteId)?.regimenIva, tiposIva), [clientes, clienteId, tiposIva]);

  const cargar = useCallback(() => {
    api.get<Resumen[]>("/presupuestos").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  function escribir(p: "nuevo" | Detalle) {
    const nuevo = p === "nuevo";
    setClienteId(nuevo ? "" : p.clienteId);
    setDiasValidez(nuevo ? "30" : String(diasEntre(p.fecha, p.validez)));
    setLineas(nuevo ? [lineaNueva(general)] : p.lineas.map(lineaGuardada));
    api.get<Cliente[]>("/clientes").then(setClientes).catch(() => setClientes([]));
    api.get<ProductoOpcion[]>("/productos").then(setProductos).catch(() => setProductos([]));
    setDetalle(null);
    setEditando(p);
  }
  async function guardar() {
    if (!clienteId) { toast("Selecciona un cliente.", "err"); return; }
    const utiles = lineasUtiles(lineas);
    if (!utiles.length) { toast("Añade al menos una línea.", "err"); return; }
    const cuerpo = {
      clienteId,
      diasValidez: diasValidez.trim() ? Number(diasValidez) || 0 : 30,
      lineas: utiles.map((l) => cuerpoLinea(l, codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen))),
    };
    if (editando && editando !== "nuevo") await api.put(`/presupuestos/${editando.id}`, cuerpo);
    else await api.post("/presupuestos", cuerpo);
    toast(editando === "nuevo" ? "Presupuesto creado." : "Presupuesto guardado.", "ok");
    setEditando(null);
    cargar();
  }
  async function abrir(r: Resumen) {
    try {
      setDetalle(await api.get<Detalle>(`/presupuestos/${r.id}`));
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo abrir.");
    }
  }
  async function aceptar() {
    if (!detalle) return;
    try {
      await api.post(`/presupuestos/${detalle.id}/aceptar`, {});
      setDetalle(null);
      toast("Presupuesto aceptado y facturado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo aceptar.", "err");
    }
  }
  async function aPedido() {
    if (!detalle) return;
    try {
      const pv = await api.post<{ numeroCompleto: string }>("/pedidos-venta/desde-presupuesto", { presupuestoId: detalle.id });
      setDetalle(null);
      toast(`Pedido ${pv.numeroCompleto} creado.`, "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo crear el pedido.", "err");
    }
  }
  async function rechazar() {
    if (!detalle) return;
    try {
      await api.post(`/presupuestos/${detalle.id}/rechazar`, {});
      setDetalle(null);
      toast("Presupuesto rechazado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo rechazar.", "err");
    }
  }

  const columnas: Columna<Resumen>[] = [
    { clave: "num", titulo: "Número", render: (r) => <strong className="mono">{r.numeroCompleto}</strong> },
    { clave: "cliente", titulo: "Cliente", render: (r) => r.clienteNombre },
    { clave: "fecha", titulo: "Fecha", render: (r) => fecha(r.fecha) },
    { clave: "validez", titulo: "Validez", render: (r) => fecha(r.validez) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (r) => estadoPill(r.estado, r.pedidoVentaId) },
    { clave: "total", titulo: "Total", suma: (t) => eur(t), numerica: true, render: (r) => <strong>{eur(r.total)}</strong> },
  ];

  const hayDescuentos = !!detalle?.lineas.some((l) => l.porcentajeDescuento);
  const pendiente = detalle && detalle.estado !== "Aceptado" && detalle.estado !== "Rechazado" && detalle.estado !== "Facturado";

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Presupuestos</h1>
        <button className="btn small" onClick={() => escribir("nuevo")}>+ Nuevo presupuesto</button>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div className="tarjeta-lista">
          <DataTable nombres={["presupuesto", "presupuestos"]} columnas={columnas} filas={lista} claveFila={(r) => r.id} onFila={abrir} vacio="Aún no hay presupuestos." />
        </div>
      )}

      {detalle && (
        <Modal titulo={`Presupuesto ${detalle.numeroCompleto}`} onCerrar={() => setDetalle(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: 8 }}>
            <div><div className="muted" style={{ fontSize: 12 }}>Cliente</div><strong>{detalle.clienteNombre}</strong></div>
            <div style={{ textAlign: "right" }}><div className="muted" style={{ fontSize: 12 }}>Validez</div><strong>{fecha(detalle.validez)}</strong><div style={{ marginTop: 4 }}>{estadoPill(detalle.estado, detalle.pedidoVentaId)}</div></div>
          </div>
          <table style={{ width: "100%", borderCollapse: "collapse", marginTop: 16, fontSize: 13 }}>
            <thead><tr>
              <th style={{ textAlign: "left", padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Descripción</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Cant.</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Precio</th>
              {hayDescuentos && <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Dto.</th>}
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>IVA</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Base</th>
            </tr></thead>
            <tbody>
              {detalle.lineas.map((l, i) => (
                <tr key={i} style={{ borderBottom: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 6px" }}><DescripcionLinea linea={l} /></td>
                  <td className="num" style={{ padding: "8px 6px" }}>{cantidad(l.cantidad)}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{eurPrecio(l.precioUnitario, 6)}</td>
                  {hayDescuentos && <td className="num" style={{ padding: "8px 6px" }}>{l.porcentajeDescuento ? `${cantidad(l.porcentajeDescuento)} %` : ""}</td>}
                  <td className="num" style={{ padding: "8px 6px" }}>{etiquetaCorta({ codigo: l.codigoIva, porcentaje: l.porcentajeIva })}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{eur(l.base)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <div style={{ maxWidth: 260, marginLeft: "auto", marginTop: 14 }}>
            <TotalDocumento etiqueta="Base imponible" valor={eur(detalle.baseImponible)} />
            <TotalDocumento etiqueta={nombreImpuesto(detalle.lineas.map((l) => l.codigoIva))} valor={eur(detalle.cuotaIva)} />
            <TotalDocumento etiqueta="Total" valor={eur(detalle.total)} fuerte />
          </div>
          {detalle.mencionPlastico && <p className="mencion-documento">{detalle.mencionPlastico}</p>}
          {pendiente && (
            <div style={{ display: "flex", gap: 8, marginTop: 18, justifyContent: "flex-end" }}>
              <button className="btn small secondary" onClick={rechazar} style={{ color: "var(--neg)" }}>Rechazar</button>
              <button className="btn small secondary" onClick={() => escribir(detalle)}>Cambiar</button>
              <button className="btn small secondary" onClick={aPedido}>Convertir en pedido</button>
              <button className="btn small" onClick={aceptar}>Aceptar y facturar</button>
            </div>
          )}
        </Modal>
      )}

      {creando && (
        <Modal ancho={780} titulo={editando === "nuevo" ? "Nuevo presupuesto" : `Presupuesto ${editando.numeroCompleto}`} onGuardar={guardar} onCerrar={() => setEditando(null)} textoGuardar={editando === "nuevo" ? "Crear presupuesto" : "Guardar"}>
          <div style={{ display: "grid", gridTemplateColumns: "1fr 140px", gap: 12 }}>
            <div>
              <label htmlFor="p_cliente">Cliente</label>
              <select id="p_cliente" value={clienteId} onChange={(e) => setClienteId(e.target.value)}>
                <option value="">— Selecciona un cliente —</option>
                {clientes.map((c) => (<option key={c.id} value={c.id}>{c.nombre}</option>))}
              </select>
            </div>
            <div>
              <label htmlFor="p_validez">Validez (días)</label>
              <input id="p_validez" type="number" value={diasValidez} onChange={(e) => setDiasValidez(e.target.value)} />
            </div>
          </div>
          <EditorLineasVenta value={lineas} onChange={setLineas} productos={productos} impuestos={impuestos} clienteId={clienteId} fecha={editando === "nuevo" ? "" : editando.fecha} ivaRegimen={ivaRegimen} oferta />
        </Modal>
      )}
    </div>
  );
}
