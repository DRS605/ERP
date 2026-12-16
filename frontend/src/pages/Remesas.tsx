import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";

interface Vencimiento { facturaId: string; numeroCompleto: string; clienteNombre: string; fecha: string; pendiente: number; }
interface Cartera { vencimientos: Vencimiento[]; }
interface Gasto { id: string; proveedorId: string | null; proveedorTexto: string | null; concepto: string; fecha: string; total: number; estado: string; }
interface Proveedor { id: string; nombre: string; }
interface Saldo { pendiente: number; }
interface DocPago { id: string; etiqueta: string; sub: string; fecha: string; pendiente: number; }

interface Fichero { fichero: string; nombreArchivo: string; numero: number; total: number; omitidos: string[]; }

const hoy = () => new Date().toISOString().slice(0, 10);

function descargar(nombre: string, contenido: string) {
  const blob = new Blob([contenido], { type: "application/octet-stream" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = nombre;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

export function Remesas() {
  const toast = useToast();
  const [pestana, setPestana] = useState<"adeudos" | "pagos">("adeudos");

  // Adeudos (facturas)
  const [facturas, setFacturas] = useState<DocPago[] | null>(null);
  // Pagos (gastos)
  const [gastos, setGastos] = useState<DocPago[] | null>(null);
  const [proveedores, setProveedores] = useState<Proveedor[]>([]);

  const [sel, setSel] = useState<Set<string>>(new Set());
  const [fechaOp, setFechaOp] = useState(hoy());
  const [formato, setFormato] = useState("sepa");
  const [resultado, setResultado] = useState<Fichero | null>(null);
  const [error, setError] = useState("");

  const cargarAdeudos = useCallback(() => {
    api.get<Cartera>("/informes/cartera-vencimientos")
      .then((c) => {
        const porFactura = new Map<string, DocPago>();
        for (const v of c.vencimientos) {
          const prev = porFactura.get(v.facturaId);
          if (prev) { prev.pendiente += v.pendiente; }
          else porFactura.set(v.facturaId, { id: v.facturaId, etiqueta: v.numeroCompleto, sub: v.clienteNombre, fecha: v.fecha, pendiente: v.pendiente });
        }
        setFacturas([...porFactura.values()]);
      })
      .catch((e: Error) => setError(e.message));
  }, []);

  const cargarPagos = useCallback(async () => {
    try {
      const lista = (await api.get<Gasto[]>("/gastos")).filter((g) => g.estado === "Registrado");
      const saldos = await Promise.all(lista.map((g) => api.get<Saldo>(`/gastos/${g.id}/saldo`).catch(() => ({ pendiente: g.total }))));
      const nombre = new Map(proveedores.map((p) => [p.id, p.nombre]));
      const docs = lista
        .map((g, i) => ({ id: g.id, etiqueta: g.concepto, sub: g.proveedorTexto || (g.proveedorId ? nombre.get(g.proveedorId) ?? "Proveedor" : "—"), fecha: g.fecha, pendiente: saldos[i].pendiente }))
        .filter((d) => d.pendiente > 0.0001);
      setGastos(docs);
    } catch (e) {
      setError((e as Error).message);
    }
  }, [proveedores]);

  useEffect(() => { api.get<Proveedor[]>("/proveedores").then(setProveedores).catch(() => setProveedores([])); }, []);
  useEffect(() => { cargarAdeudos(); }, [cargarAdeudos]);
  useEffect(() => { cargarPagos(); }, [cargarPagos]);

  // Reset selección/formato al cambiar de pestaña
  useEffect(() => {
    setSel(new Set());
    setResultado(null);
    setFormato(pestana === "adeudos" ? "sepa" : "transferencia");
  }, [pestana]);

  const docs = pestana === "adeudos" ? facturas : gastos;
  const seleccionados = useMemo(() => (docs ?? []).filter((d) => sel.has(d.id)), [docs, sel]);
  const totalSel = useMemo(() => seleccionados.reduce((s, d) => s + d.pendiente, 0), [seleccionados]);

  function alternar(id: string) {
    setSel((prev) => { const n = new Set(prev); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  }
  function todos() {
    setSel((prev) => (prev.size === (docs?.length ?? 0) ? new Set() : new Set((docs ?? []).map((d) => d.id))));
  }

  async function generar() {
    setError("");
    const ids = [...sel];
    if (ids.length === 0) return;
    let r: Fichero | null = null;
    try {
      if (pestana === "adeudos") {
        if (formato === "sepa") {
          const d = await api.post<{ ficheroXml: string; nombreArchivo: string; numeroAdeudos: number; total: number; omitidas: string[] }>("/tesoreria/remesa", { facturaIds: ids, fechaCobro: fechaOp || null });
          r = { fichero: d.ficheroXml, nombreArchivo: d.nombreArchivo, numero: d.numeroAdeudos, total: d.total, omitidos: d.omitidas };
        } else {
          const d = await api.post<{ fichero: string; nombreArchivo: string; numeroRegistros: number; total: number; omitidos: string[] }>("/tesoreria/cuaderno19", { facturaIds: ids, fechaCobro: fechaOp || null });
          r = { fichero: d.fichero, nombreArchivo: d.nombreArchivo, numero: d.numeroRegistros, total: d.total, omitidos: d.omitidos };
        }
      } else {
        if (formato === "transferencia") {
          const d = await api.post<{ fichero: string; nombreArchivo: string; numeroPagos: number; total: number; omitidos: string[] }>("/tesoreria/transferencias", { gastoIds: ids, fechaPago: fechaOp || null });
          r = { fichero: d.fichero, nombreArchivo: d.nombreArchivo, numero: d.numeroPagos, total: d.total, omitidos: d.omitidos };
        } else {
          const d = await api.post<{ fichero: string; nombreArchivo: string; numeroRegistros: number; total: number; omitidos: string[] }>("/tesoreria/confirming", { gastoIds: ids, fechaPago: fechaOp || null });
          r = { fichero: d.fichero, nombreArchivo: d.nombreArchivo, numero: d.numeroRegistros, total: d.total, omitidos: d.omitidos };
        }
      }
    } catch (e) {
      setError((e as Error).message);
      return;
    }
    if (!r) return;
    setResultado(r);
    if (r.numero > 0) {
      descargar(r.nombreArchivo, r.fichero);
      toast(`Fichero generado: ${r.numero} operaciones.`, "ok");
    } else {
      toast("Ninguna operación pudo incluirse en la remesa.", "err");
    }
  }

  const formatos = pestana === "adeudos"
    ? [{ v: "sepa", t: "SEPA pain.008 (Norma 19.14)" }, { v: "cuaderno19", t: "Cuaderno 19 clásico (CSB)" }]
    : [{ v: "transferencia", t: "Transferencias SEPA pain.001 (Cuaderno 34)" }, { v: "confirming", t: "Confirming (Cuaderno 68)" }];

  return (
    <div>
      <h1 style={{ marginTop: 0 }}>Remesas</h1>
      <div style={{ display: "flex", gap: 4, borderBottom: "1px solid var(--line)", marginBottom: 16 }}>
        {(["adeudos", "pagos"] as const).map((p) => (
          <button key={p} onClick={() => setPestana(p)}
            className={pestana === p ? "btn small" : "btn small ghost"}
            style={{ borderRadius: "var(--radius) var(--radius) 0 0", borderBottom: pestana === p ? "2px solid var(--brand1)" : "2px solid transparent" }}>
            {p === "adeudos" ? "Adeudos a clientes" : "Pagos a proveedores"}
          </button>
        ))}
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      <div style={{ display: "flex", gap: 12, flexWrap: "wrap", alignItems: "flex-end", marginBottom: 12 }}>
        <div>
          <label htmlFor="re_formato">Formato</label>
          <select id="re_formato" value={formato} onChange={(e) => setFormato(e.target.value)}>
            {formatos.map((f) => (<option key={f.v} value={f.v}>{f.t}</option>))}
          </select>
        </div>
        <div>
          <label htmlFor="re_fecha">{pestana === "adeudos" ? "Fecha de cobro" : "Fecha de pago"}</label>
          <input id="re_fecha" type="date" value={fechaOp} onChange={(e) => setFechaOp(e.target.value)} />
        </div>
        <div style={{ marginLeft: "auto", display: "flex", alignItems: "center", gap: 10 }}>
          <span className="pill">{seleccionados.length} seleccionados · {eur(totalSel)}</span>
          <button className="btn" onClick={generar} disabled={sel.size === 0}>Generar fichero</button>
        </div>
      </div>

      {docs === null && !error && <p className="muted">Cargando…</p>}
      {docs && docs.length === 0 && <p className="muted">{pestana === "adeudos" ? "No hay facturas pendientes de cobro." : "No hay gastos pendientes de pago."}</p>}
      {docs && docs.length > 0 && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "hidden" }}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "10px 12px", width: 36 }}>
                  <input type="checkbox" aria-label="Seleccionar todos" checked={sel.size === docs.length && docs.length > 0} onChange={todos} />
                </th>
                <th style={{ padding: "10px 12px" }}>{pestana === "adeudos" ? "Factura" : "Concepto"}</th>
                <th style={{ padding: "10px 12px" }}>{pestana === "adeudos" ? "Cliente" : "Proveedor"}</th>
                <th style={{ padding: "10px 12px" }}>Fecha</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>Pendiente</th>
              </tr>
            </thead>
            <tbody>
              {docs.map((d) => (
                <tr key={d.id} style={{ borderTop: "1px solid var(--line)", cursor: "pointer", background: sel.has(d.id) ? "var(--surface-2, transparent)" : undefined }} onClick={() => alternar(d.id)}>
                  <td style={{ padding: "8px 12px" }}><input type="checkbox" checked={sel.has(d.id)} onChange={() => alternar(d.id)} onClick={(e) => e.stopPropagation()} aria-label={`Seleccionar ${d.etiqueta}`} /></td>
                  <td style={{ padding: "8px 12px" }}><strong>{d.etiqueta}</strong></td>
                  <td style={{ padding: "8px 12px" }}>{d.sub}</td>
                  <td style={{ padding: "8px 12px" }}>{fecha(d.fecha)}</td>
                  <td style={{ padding: "8px 12px", textAlign: "right", fontWeight: 600 }}>{eur(d.pendiente)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {resultado && (
        <div style={{ marginTop: 16, background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", padding: 14 }}>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 8, flexWrap: "wrap" }}>
            <div>
              <strong>{resultado.nombreArchivo}</strong>
              <div className="muted" style={{ fontSize: 13 }}>{resultado.numero} operaciones · {eur(resultado.total)}</div>
            </div>
            <button className="btn small secondary" onClick={() => descargar(resultado.nombreArchivo, resultado.fichero)}>Descargar de nuevo</button>
          </div>
          {resultado.omitidos.length > 0 && (
            <div style={{ marginTop: 10 }}>
              <div className="muted" style={{ fontSize: 12, marginBottom: 4 }}>Omitidos ({resultado.omitidos.length}):</div>
              <ul style={{ margin: 0, paddingLeft: 18, fontSize: 13 }}>
                {resultado.omitidos.map((o, i) => (<li key={i}>{o}</li>))}
              </ul>
            </div>
          )}
        </div>
      )}
    </div>
  );
}
