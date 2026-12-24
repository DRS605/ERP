import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { descargarListado } from "../lib/listadoTerceros";
import { eur, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { SelectorIva } from "../components/SelectorIva";
import { impuestosDeCompra, useImpuestos } from "../lib/impuestos";

interface Recibida {
  id: string;
  origen: string;
  fechaRecepcion: string;
  remitenteCorreo: string | null;
  asuntoCorreo: string | null;
  nombreArchivo: string;
  tamanoBytes: number;
  estado: string;
  proveedorId: string | null;
  proveedorTexto: string | null;
  numeroFactura: string | null;
  fechaFactura: string | null;
  baseImponible: number | null;
  codigoIva: string | null;
  porcentajeIrpf: number | null;
  gastoId: string | null;
  motivoRechazo: string | null;
}
interface Proveedor { id: string; nombre: string; }

function estadoPill(e: string) {
  const t = e === "Contabilizada" || e === "Validada" ? "ok" : e === "Rechazada" ? "err" : "warn";
  return <span className={`pill ${t}`}>{e}</span>;
}

interface Revision {
  proveedorId: string;
  proveedorTexto: string;
  numeroFactura: string;
  fechaFactura: string;
  baseImponible: string;
  codigoIva: string;
  porcentajeIrpf: string;
}

export function Recepcion() {
  const toast = useToast();
  const [lista, setLista] = useState<Recibida[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const { impuestos, general } = useImpuestos();
  const deCompra = useMemo(() => impuestosDeCompra(impuestos), [impuestos]);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Recibida | null>(null);
  const [rev, setRev] = useState<Revision | null>(null);

  const cargar = useCallback(() => {
    api.get<Recibida[]>("/recepcion/facturas").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([]));
  }, []);

  function abrir(r: Recibida) {
    setRev({
      proveedorId: r.proveedorId ?? "",
      proveedorTexto: r.proveedorTexto ?? "",
      numeroFactura: r.numeroFactura ?? "",
      fechaFactura: r.fechaFactura ?? "",
      baseImponible: r.baseImponible != null ? String(r.baseImponible) : "",
      codigoIva: r.codigoIva ?? general,
      porcentajeIrpf: r.porcentajeIrpf != null ? String(r.porcentajeIrpf) : "0",
    });
    setSel(r);
  }
  async function validar() {
    if (!sel || !rev) return;
    try {
      await api.post(`/recepcion/facturas/${sel.id}/validar`, {
        baseImponible: Number(rev.baseImponible) || 0,
        fechaFactura: rev.fechaFactura || null,
        proveedorId: rev.proveedorId || null,
        proveedorTexto: rev.proveedorId ? null : rev.proveedorTexto.trim() || null,
        numeroFactura: rev.numeroFactura.trim() || null,
        codigoIva: rev.codigoIva,
        porcentajeIrpf: Number(rev.porcentajeIrpf) || 0,
      });
      setSel(null);
      toast("Factura validada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo validar.", "err");
    }
  }
  async function contabilizar() {
    if (!sel) return;
    try {
      await api.post(`/recepcion/facturas/${sel.id}/contabilizar`, {});
      setSel(null);
      toast("Factura contabilizada como gasto.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo contabilizar.", "err");
    }
  }
  async function rechazar() {
    if (!sel) return;
    const motivo = window.prompt("Motivo del rechazo:") ?? undefined;
    try {
      await api.post(`/recepcion/facturas/${sel.id}/rechazar`, { motivo: motivo || null });
      setSel(null);
      toast("Factura rechazada.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo rechazar.", "err");
    }
  }

  const columnas: Columna<Recibida>[] = [
    { clave: "fecha", titulo: "Recibida", render: (r) => fecha(r.fechaRecepcion.slice(0, 10)) },
    { clave: "archivo", titulo: "Documento", render: (r) => (<span><strong>{r.nombreArchivo}</strong>{r.asuntoCorreo && <div className="muted" style={{ fontSize: 12 }}>{r.asuntoCorreo}</div>}</span>) },
    { clave: "prov", titulo: "Proveedor", render: (r) => r.proveedorTexto ?? <span className="muted">Pendiente de revisar</span> },
    { clave: "num", titulo: "Nº factura", render: (r) => r.numeroFactura ?? <span className="muted">—</span> },
    { clave: "base", titulo: "Base", suma: (t) => eur(t), numerica: true, render: (r) => (r.baseImponible != null ? eur(r.baseImponible) : <span className="muted">—</span>) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (r) => estadoPill(r.estado) },
  ];

  const yaCerrada = sel && (sel.estado === "Contabilizada" || sel.estado === "Rechazada");

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16 }}>
        <h1 style={{ margin: 0 }}>Buzón de facturas</h1>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div className="tarjeta-lista">
          <DataTable nombres={["documento", "documentos"]} exportarComo="facturas-recibidas" columnas={columnas} filas={lista} claveFila={(r) => r.id} onFila={abrir} vacio="Buzón vacío. Las facturas de proveedor llegan por correo o por carga manual." />
        </div>
      )}

      {sel && rev && (
        <Modal titulo={sel.nombreArchivo} onCerrar={() => setSel(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", flexWrap: "wrap", gap: 8, marginBottom: 6 }}>
            <div className="muted" style={{ fontSize: 12.5 }}>{sel.origen}{sel.remitenteCorreo ? ` · ${sel.remitenteCorreo}` : ""}</div>
            <div>{estadoPill(sel.estado)}</div>
          </div>
          <button type="button" className="btn small ghost" onClick={() => descargarListado(`/recepcion/facturas/${sel.id}/documento`, sel.nombreArchivo).catch((e: Error) => toast(e.message, "err"))}>Ver documento</button>

          {!yaCerrada && (
            <>
              <label htmlFor="r_prov">Proveedor</label>
              <select id="r_prov" value={rev.proveedorId} onChange={(e) => setRev({ ...rev, proveedorId: e.target.value })}>
                <option value="">Otro, sin ficha</option>
                {proveedores.map((p) => (<option key={p.id} value={p.id}>{p.nombre}</option>))}
              </select>
              {!rev.proveedorId && (
                <>
                  <label htmlFor="r_provtxt">Nombre del proveedor</label>
                  <input id="r_provtxt" value={rev.proveedorTexto} onChange={(e) => setRev({ ...rev, proveedorTexto: e.target.value })} />
                </>
              )}
              <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
                <div>
                  <label htmlFor="r_num">Nº factura</label>
                  <input id="r_num" value={rev.numeroFactura} onChange={(e) => setRev({ ...rev, numeroFactura: e.target.value })} />
                </div>
                <div>
                  <label htmlFor="r_fecha">Fecha factura</label>
                  <input id="r_fecha" type="date" value={rev.fechaFactura} onChange={(e) => setRev({ ...rev, fechaFactura: e.target.value })} />
                </div>
              </div>
              <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr 1fr", gap: 12 }}>
                <div>
                  <label htmlFor="r_base">Base (€)</label>
                  <input id="r_base" type="number" step="0.01" value={rev.baseImponible} onChange={(e) => setRev({ ...rev, baseImponible: e.target.value })} />
                </div>
                <div>
                  <label htmlFor="r_iva">IVA</label>
                  <SelectorIva corto id="r_iva" valor={rev.codigoIva} opciones={deCompra} onCambio={(codigoIva) => setRev({ ...rev, codigoIva })} />
                </div>
                <div>
                  <label htmlFor="r_irpf">IRPF (%)</label>
                  <input id="r_irpf" type="number" value={rev.porcentajeIrpf} onChange={(e) => setRev({ ...rev, porcentajeIrpf: e.target.value })} />
                </div>
              </div>
            </>
          )}
          {sel.estado === "Rechazada" && sel.motivoRechazo && (
            <p className="muted" style={{ marginTop: 12 }}>Motivo del rechazo: {sel.motivoRechazo}</p>
          )}

          {!yaCerrada && (
            <div style={{ display: "flex", gap: 8, marginTop: 18, justifyContent: "flex-end", flexWrap: "wrap" }}>
              <button className="btn small secondary" onClick={rechazar} style={{ color: "var(--neg)" }}>Rechazar</button>
              {sel.estado === "Validada" ? (
                <button className="btn small" onClick={contabilizar}>Contabilizar como gasto</button>
              ) : (
                <button className="btn small" onClick={validar}>Validar</button>
              )}
            </div>
          )}
        </Modal>
      )}
    </div>
  );
}
