import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { eur, fecha } from "../lib/format";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

interface Financiacion {
  id: string;
  tipo: string;
  descripcion: string;
  entidad: string | null;
  capital: number;
  tipoInteresAnual: number;
  numeroCuotas: number;
  periodicidadMeses: number;
  valorResidual: number;
  cuotasPagadas: number;
  estado: string;
  cuotaPeriodica: number;
  pendienteActual: number;
  proximaCuota: string | null;
}
interface LineaCuadro {
  numero: number;
  fecha: string;
  cuota: number;
  interes: number;
  amortizacion: number;
  pendiente: number;
  pagada: boolean;
}
interface Form {
  tipo: string;
  descripcion: string;
  entidad: string;
  capital: string;
  tipoInteresAnual: string;
  numeroCuotas: string;
  periodicidadMeses: string;
  fechaPrimeraCuota: string;
  valorResidual: string;
}
const hoy = () => new Date().toISOString().slice(0, 10);
const vacio = (): Form => ({
  tipo: "Prestamo", descripcion: "", entidad: "", capital: "", tipoInteresAnual: "",
  numeroCuotas: "12", periodicidadMeses: "1", fechaPrimeraCuota: hoy(), valorResidual: "0",
});

function estadoPill(e: string) {
  if (e === "Vigente") return <span className="pill ok">Vigente</span>;
  if (e === "Cancelada") return <span className="pill err">Cancelada</span>;
  return <span className="pill">{e}</span>;
}

export function Financiacion() {
  const toast = useToast();
  const [lista, setLista] = useState<Financiacion[] | null>(null);
  const [error, setError] = useState("");
  const [nuevo, setNuevo] = useState(false);
  const [form, setForm] = useState<Form>(vacio());
  const [cuadro, setCuadro] = useState<{ f: Financiacion; lineas: LineaCuadro[] } | null>(null);

  const cargar = useCallback(() => {
    api.get<Financiacion[]>("/financiacion").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const kpis = useMemo(() => {
    const vivas = (lista ?? []).filter((f) => f.estado === "Vigente");
    return { num: vivas.length, pendiente: vivas.reduce((s, f) => s + f.pendienteActual, 0) };
  }, [lista]);

  async function crear() {
    const r = await api.post<Financiacion>("/financiacion", {
      tipo: form.tipo,
      descripcion: form.descripcion.trim(),
      entidad: form.entidad.trim() || null,
      capital: Number(form.capital) || 0,
      tipoInteresAnual: Number(form.tipoInteresAnual) || 0,
      numeroCuotas: Number(form.numeroCuotas) || 0,
      periodicidadMeses: Number(form.periodicidadMeses) || 1,
      fechaPrimeraCuota: form.fechaPrimeraCuota,
      valorResidual: Number(form.valorResidual) || 0,
    }).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    setNuevo(false);
    toast("Financiación dada de alta.", "ok");
    cargar();
  }

  async function verCuadro(f: Financiacion) {
    const lineas = await api.get<LineaCuadro[]>(`/financiacion/${f.id}/cuadro`).catch(() => [] as LineaCuadro[]);
    setCuadro({ f, lineas });
  }
  async function cuota(f: Financiacion, deshacer: boolean) {
    const r = await api.post<Financiacion>(`/financiacion/${f.id}/cuota`, { deshacer }).catch((e: Error) => { toast(e.message, "err"); return null; });
    if (!r) return;
    toast(deshacer ? "Cuota deshecha." : "Cuota marcada como pagada.", "ok");
    setCuadro(null);
    cargar();
  }
  async function cancelar(f: Financiacion) {
    await api.post(`/financiacion/${f.id}/cancelar`).catch((e: Error) => toast(e.message, "err"));
    toast("Financiación cancelada.", "ok");
    setCuadro(null);
    cargar();
  }

  const columnas: Columna<Financiacion>[] = [
    { clave: "desc", titulo: "Descripción", render: (f) => <strong>{f.descripcion}</strong> },
    { clave: "tipo", titulo: "Tipo", render: (f) => f.tipo },
    { clave: "entidad", titulo: "Entidad", render: (f) => f.entidad || "—" },
    { clave: "capital", titulo: "Capital", numerica: true, render: (f) => eur(f.capital) },
    { clave: "cuota", titulo: "Cuota", numerica: true, render: (f) => eur(f.cuotaPeriodica) },
    { clave: "prog", titulo: "Pagadas", numerica: true, render: (f) => `${f.cuotasPagadas}/${f.numeroCuotas}` },
    { clave: "prox", titulo: "Próxima", render: (f) => (f.proximaCuota ? fecha(f.proximaCuota) : "—") },
    { clave: "pend", titulo: "Pendiente", numerica: true, render: (f) => <strong>{eur(f.pendienteActual)}</strong> },
    { clave: "estado", titulo: "Estado", render: (f) => estadoPill(f.estado) },
  ];

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Financiación</h1>
        <div style={{ display: "flex", gap: 8, alignItems: "center" }}>
          {lista && <span className="pill">{kpis.num} vigentes · {eur(kpis.pendiente)} pendiente</span>}
          <button className="btn" onClick={() => { setForm(vacio()); setNuevo(true); }}>Nueva financiación</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {lista === null && !error && <p className="muted">Cargando…</p>}
      {lista && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", boxShadow: "var(--shadow)", overflow: "hidden" }}>
          <DataTable columnas={columnas} filas={lista} claveFila={(f) => f.id} onFila={verCuadro} vacio="No hay préstamos ni leasing registrados." />
        </div>
      )}

      {nuevo && (
        <Modal titulo="Nueva financiación" onGuardar={crear} onCerrar={() => setNuevo(false)} textoGuardar="Dar de alta">
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="fi_tipo">Tipo</label>
              <select id="fi_tipo" value={form.tipo} onChange={(e) => setForm({ ...form, tipo: e.target.value })}>
                <option value="Prestamo">Préstamo</option>
                <option value="Leasing">Leasing / renting</option>
              </select>
            </div>
            <div>
              <label htmlFor="fi_entidad">Entidad</label>
              <input id="fi_entidad" value={form.entidad} onChange={(e) => setForm({ ...form, entidad: e.target.value })} placeholder="Banco" />
            </div>
          </div>
          <label htmlFor="fi_desc">Descripción</label>
          <input id="fi_desc" value={form.descripcion} onChange={(e) => setForm({ ...form, descripcion: e.target.value })} placeholder="Préstamo furgoneta" />
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="fi_capital">Capital (€)</label>
              <input id="fi_capital" type="number" step="0.01" value={form.capital} onChange={(e) => setForm({ ...form, capital: e.target.value })} />
            </div>
            <div>
              <label htmlFor="fi_interes">Interés anual (%)</label>
              <input id="fi_interes" type="number" step="0.01" value={form.tipoInteresAnual} onChange={(e) => setForm({ ...form, tipoInteresAnual: e.target.value })} />
            </div>
            <div>
              <label htmlFor="fi_cuotas">Nº cuotas</label>
              <input id="fi_cuotas" type="number" value={form.numeroCuotas} onChange={(e) => setForm({ ...form, numeroCuotas: e.target.value })} />
            </div>
            <div>
              <label htmlFor="fi_period">Periodicidad (meses)</label>
              <input id="fi_period" type="number" value={form.periodicidadMeses} onChange={(e) => setForm({ ...form, periodicidadMeses: e.target.value })} />
            </div>
            <div>
              <label htmlFor="fi_primera">Primera cuota</label>
              <input id="fi_primera" type="date" value={form.fechaPrimeraCuota} onChange={(e) => setForm({ ...form, fechaPrimeraCuota: e.target.value })} />
            </div>
            <div>
              <label htmlFor="fi_residual">Valor residual (€)</label>
              <input id="fi_residual" type="number" step="0.01" value={form.valorResidual} onChange={(e) => setForm({ ...form, valorResidual: e.target.value })} />
            </div>
          </div>
        </Modal>
      )}

      {cuadro && (
        <Modal titulo={`Cuadro · ${cuadro.f.descripcion}`} onCerrar={() => setCuadro(null)}>
          <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", gap: 8, flexWrap: "wrap", marginBottom: 12 }}>
            <span className="muted">{cuadro.f.tipo} · {eur(cuadro.f.capital)} · {cuadro.f.cuotasPagadas}/{cuadro.f.numeroCuotas} pagadas</span>
            {cuadro.f.estado === "Vigente" && (
              <div style={{ display: "flex", gap: 8 }}>
                <button className="btn small secondary" onClick={() => cuota(cuadro.f, true)} disabled={cuadro.f.cuotasPagadas === 0}>Deshacer última</button>
                <button className="btn small" onClick={() => cuota(cuadro.f, false)} disabled={cuadro.f.cuotasPagadas >= cuadro.f.numeroCuotas}>Pagar siguiente</button>
                <button className="btn small ghost" onClick={() => cancelar(cuadro.f)}>Cancelar</button>
              </div>
            )}
          </div>
          <div style={{ maxHeight: 360, overflow: "auto" }}>
            <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
              <thead>
                <tr style={{ textAlign: "right", color: "var(--muted)" }}>
                  <th style={{ textAlign: "left" }}>#</th><th style={{ textAlign: "left" }}>Fecha</th>
                  <th>Cuota</th><th>Interés</th><th>Amortización</th><th>Pendiente</th>
                </tr>
              </thead>
              <tbody>
                {cuadro.lineas.map((l) => (
                  <tr key={l.numero} style={{ borderTop: "1px solid var(--line)", textAlign: "right", opacity: l.pagada ? 0.55 : 1 }}>
                    <td style={{ textAlign: "left" }}>{l.pagada ? "✓ " : ""}{l.numero}</td>
                    <td style={{ textAlign: "left" }}>{fecha(l.fecha)}</td>
                    <td>{eur(l.cuota)}</td><td>{eur(l.interes)}</td><td>{eur(l.amortizacion)}</td><td>{eur(l.pendiente)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Modal>
      )}
    </div>
  );
}
