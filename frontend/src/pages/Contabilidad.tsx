import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { useConsulta } from "../lib/ruta";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";
import { PendientesContables } from "../components/PendientesContables";
import { RegularizacionExistencias } from "../components/RegularizacionExistencias";

interface Apunte { id: string; cuentaCodigo: string; concepto: string | null; debe: number; haber: number; }
interface Asiento { id: string; ejercicio: number; numero: number; fecha: string; concepto: string; origen: string; total: number; apuntes: Apunte[]; }
interface Cuenta { id: string; codigo: string; nombre: string; grupo: number; }
interface LineaMayor { apunteId: string; fecha: string; numero: number; concepto: string; debe: number; haber: number; saldoAcumulado: number; }

interface LineaAsiento { cuentaCodigo: string; debe: string; haber: string; concepto: string; }
const lineaVacia: LineaAsiento = { cuentaCodigo: "", debe: "", haber: "", concepto: "" };

export function Contabilidad() {
  const toast = useToast();
  const [tab, setTab] = useState<"diario" | "cuentas" | "pendientes" | "existencias">(useConsulta().get("ver") === "pendientes" ? "pendientes" : "diario");
  const [diario, setDiario] = useState<Asiento[] | null>(null);
  const [cuentas, setCuentas] = useState<Cuenta[] | null>(null);
  const [error, setError] = useState("");
  const [asiento, setAsiento] = useState<Asiento | null>(null);
  const [mayor, setMayor] = useState<{ cuenta: Cuenta; lineas: LineaMayor[] } | null>(null);
  const [creando, setCreando] = useState(false);
  const [fechaAs, setFechaAs] = useState(hoyIso());
  const [concepto, setConcepto] = useState("");
  const [lineas, setLineas] = useState<LineaAsiento[]>([{ ...lineaVacia }, { ...lineaVacia }]);

  const cargar = useCallback(() => {
    api.get<Asiento[]>("/contabilidad/diario").then(setDiario).catch((e: Error) => setError(e.message));
    api.get<Cuenta[]>("/contabilidad/cuentas").then(setCuentas).catch(() => setCuentas([]));
  }, []);
  useEffect(cargar, [cargar]);

  async function abrirMayor(c: Cuenta) {
    try {
      const lineas = await api.get<LineaMayor[]>(`/contabilidad/mayor/${encodeURIComponent(c.codigo)}`);
      setMayor({ cuenta: c, lineas });
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo abrir el mayor.", "err");
    }
  }

  const totales = useMemo(() => {
    let debe = 0, haber = 0;
    for (const l of lineas) { debe += Number(l.debe) || 0; haber += Number(l.haber) || 0; }
    return { debe, haber, descuadre: Math.round((debe - haber) * 100) / 100 };
  }, [lineas]);

  function setLinea(i: number, cambios: Partial<LineaAsiento>) {
    setLineas((ls) => ls.map((x, j) => (j === i ? { ...x, ...cambios } : x)));
  }
  function abrirNuevo() {
    setFechaAs(hoyIso());
    setConcepto("");
    setLineas([{ ...lineaVacia }, { ...lineaVacia }]);
    setCreando(true);
  }
  async function crear() {
    const utiles = lineas.filter((l) => l.cuentaCodigo.trim() && (Number(l.debe) || Number(l.haber)));
    if (utiles.length < 2) { toast("Un asiento necesita al menos dos apuntes.", "err"); return; }
    if (totales.descuadre !== 0) { toast(`El asiento está descuadrado (${eur(totales.descuadre)}).`, "err"); return; }
    await api.post("/contabilidad/asientos", {
      fecha: fechaAs,
      concepto: concepto.trim(),
      lineas: utiles.map((l) => ({ cuentaCodigo: l.cuentaCodigo.trim(), debe: Number(l.debe) || 0, haber: Number(l.haber) || 0, concepto: l.concepto.trim() || null })),
    });
    setCreando(false);
    toast("Asiento contabilizado.", "ok");
    cargar();
  }

  const colDiario: Columna<Asiento>[] = [
    { clave: "num", titulo: "Nº", numerica: true, render: (a) => <strong className="mono">{a.numero}</strong> },
    { clave: "fecha", titulo: "Fecha", render: (a) => fecha(a.fecha) },
    { clave: "concepto", titulo: "Concepto", render: (a) => a.concepto },
    { clave: "origen", titulo: "Origen", filtro: "opciones", render: (a) => <span className="pill">{a.origen}</span> },
    { clave: "total", titulo: "Importe", numerica: true, render: (a) => <strong>{eur(a.total)}</strong> },
  ];
  const colCuentas: Columna<Cuenta>[] = [
    { clave: "codigo", titulo: "Cuenta", render: (c) => <strong className="mono">{c.codigo}</strong> },
    { clave: "nombre", titulo: "Nombre", render: (c) => c.nombre },
    { clave: "grupo", titulo: "Grupo", numerica: true, render: (c) => c.grupo },
  ];

  const sugerencias = cuentas ?? [];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Contabilidad</h1>
        <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
          <button className={tab === "diario" ? "btn small" : "btn small secondary"} onClick={() => setTab("diario")}>Diario</button>
          <button className={tab === "cuentas" ? "btn small" : "btn small secondary"} onClick={() => setTab("cuentas")}>Plan de cuentas</button>
          <button className={tab === "pendientes" ? "btn small" : "btn small secondary"} onClick={() => setTab("pendientes")}>Pendientes</button>
          <button className={tab === "existencias" ? "btn small" : "btn small secondary"} onClick={() => setTab("existencias")}>Existencias</button>
          <button className="btn small" onClick={abrirNuevo}>+ Nuevo asiento</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}

      {tab === "diario" && (
        diario === null ? <p className="muted">Cargando…</p> : (
          <div className="tarjeta-lista">
            <DataTable nombres={["asiento", "asientos"]} exportarComo="diario" columnas={colDiario} filas={diario} claveFila={(a) => a.id} onFila={setAsiento} vacio="El diario está vacío." />
          </div>
        )
      )}
      {tab === "cuentas" && (
        cuentas === null ? <p className="muted">Cargando…</p> : (
          <div className="tarjeta-lista">
            <DataTable nombres={["cuenta", "cuentas"]} exportarComo="plan-de-cuentas" columnas={colCuentas} filas={cuentas} claveFila={(c) => c.id} onFila={abrirMayor} vacio="Sin cuentas en el plan contable." />
          </div>
        )
      )}

      {tab === "pendientes" && <PendientesContables onContabilizado={cargar} />}
      {tab === "existencias" && <RegularizacionExistencias onContabilizado={cargar} />}

      {asiento && (
        <Modal titulo={`Asiento ${asiento.numero} · ${fecha(asiento.fecha)}`} onCerrar={() => setAsiento(null)}>
          <p style={{ marginTop: 0 }}>{asiento.concepto} <span className="pill" style={{ marginLeft: 8 }}>{asiento.origen}</span></p>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead><tr>
              <th style={{ textAlign: "left", padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Cuenta</th>
              <th style={{ textAlign: "left", padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Concepto</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Debe</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Haber</th>
            </tr></thead>
            <tbody>
              {asiento.apuntes.map((p) => (
                <tr key={p.id} style={{ borderBottom: "1px solid var(--line)" }}>
                  <td className="mono" style={{ padding: "8px 6px" }}>{p.cuentaCodigo}</td>
                  <td style={{ padding: "8px 6px" }}>{p.concepto ?? ""}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{p.debe ? eur(p.debe) : ""}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{p.haber ? eur(p.haber) : ""}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Modal>
      )}

      {mayor && (
        <Modal titulo={`Mayor · ${mayor.cuenta.codigo} ${mayor.cuenta.nombre}`} onCerrar={() => setMayor(null)}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead><tr>
              <th style={{ textAlign: "left", padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Fecha</th>
              <th style={{ textAlign: "left", padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Concepto</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Debe</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Haber</th>
              <th className="num" style={{ padding: "8px 6px", borderBottom: "1px solid var(--line)", color: "var(--muted)", fontSize: 12 }}>Saldo</th>
            </tr></thead>
            <tbody>
              {mayor.lineas.length === 0 && <tr><td colSpan={5} className="muted" style={{ padding: "12px 6px" }}>Sin movimientos.</td></tr>}
              {mayor.lineas.map((l) => (
                <tr key={l.apunteId} style={{ borderBottom: "1px solid var(--line)" }}>
                  <td style={{ padding: "8px 6px" }}>{fecha(l.fecha)}</td>
                  <td style={{ padding: "8px 6px" }}>{l.concepto}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{l.debe ? eur(l.debe) : ""}</td>
                  <td className="num" style={{ padding: "8px 6px" }}>{l.haber ? eur(l.haber) : ""}</td>
                  <td className="num" style={{ padding: "8px 6px" }}><strong>{eur(l.saldoAcumulado)}</strong></td>
                </tr>
              ))}
            </tbody>
          </table>
        </Modal>
      )}

      {creando && (
        <Modal titulo="Nuevo asiento" onGuardar={crear} onCerrar={() => setCreando(false)} textoGuardar="Contabilizar">
          <datalist id="cuentas-contables">
            {sugerencias.map((c) => (<option key={c.id} value={c.codigo}>{c.nombre}</option>))}
          </datalist>
          <div style={{ display: "grid", gridTemplateColumns: "140px 1fr", gap: 12 }}>
            <div>
              <label htmlFor="as_fecha">Fecha</label>
              <input id="as_fecha" type="date" value={fechaAs} onChange={(e) => setFechaAs(e.target.value)} />
            </div>
            <div>
              <label htmlFor="as_concepto">Concepto</label>
              <input id="as_concepto" value={concepto} onChange={(e) => setConcepto(e.target.value)} />
            </div>
          </div>
          <div style={{ marginTop: 14 }}>
            <div className="cabecera-filas" style={{ gridTemplateColumns: "100px 1fr 90px 90px 26px" }}>
              <span>Cuenta</span><span>Concepto</span><span className="num">Debe</span><span className="num">Haber</span><span />
            </div>
            {lineas.map((l, i) => (
              <div key={i} style={{ display: "grid", gridTemplateColumns: "100px 1fr 90px 90px 26px", gap: 6, marginBottom: 6 }}>
                <input className="mono" list="cuentas-contables" value={l.cuentaCodigo} onChange={(e) => setLinea(i, { cuentaCodigo: e.target.value })} aria-label="Cuenta" />
                <input value={l.concepto} onChange={(e) => setLinea(i, { concepto: e.target.value })} aria-label="Concepto" />
                <input type="number" step="0.01" value={l.debe} onChange={(e) => setLinea(i, { debe: e.target.value })} aria-label="Debe" />
                <input type="number" step="0.01" value={l.haber} onChange={(e) => setLinea(i, { haber: e.target.value })} aria-label="Haber" />
                <button className="btn small secondary" type="button" aria-label="Quitar" onClick={() => setLineas(lineas.length > 2 ? lineas.filter((_, j) => j !== i) : lineas)}>×</button>
              </div>
            ))}
            <button className="btn small ghost" type="button" onClick={() => setLineas([...lineas, { ...lineaVacia }])}>+ Añadir apunte</button>
          </div>
          <div style={{ maxWidth: 300, marginLeft: "auto", marginTop: 14 }}>
            <Tot etiqueta="Suma Debe" valor={eur(totales.debe)} />
            <Tot etiqueta="Suma Haber" valor={eur(totales.haber)} />
            <div style={{ display: "flex", justifyContent: "space-between", padding: "6px 0", borderTop: "1px solid var(--line)", fontWeight: 750, color: totales.descuadre === 0 ? "var(--pos)" : "var(--neg)" }}>
              <span>{totales.descuadre === 0 ? "Cuadrado" : "Descuadre"}</span>
              <span>{totales.descuadre === 0 ? "✓" : eur(totales.descuadre)}</span>
            </div>
          </div>
        </Modal>
      )}
    </div>
  );
}

function Tot({ etiqueta, valor }: { etiqueta: string; valor: string }) {
  return (
    <div style={{ display: "flex", justifyContent: "space-between", padding: "6px 0" }}>
      <span className="muted">{etiqueta}</span>
      <span>{valor}</span>
    </div>
  );
}
