import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { cantidad } from "../lib/format";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Modal } from "../components/Modal";

/** Las 15 clases de `ClaseIva` del servidor (Catálogo). */
type Clase =
  | "Ordinario" | "Exento" | "NoSujeto" | "InversionSujetoPasivo" | "Importacion" | "Intracomunitario"
  | "Viajeros" | "BienesUsados" | "AgenciasViajes" | "OroInversion" | "CriterioCaja"
  | "AgriculturaCompensacion" | "Exportacion" | "VentanillaUnicaOSS" | "Igic";

const CLASES: { valor: Clase; etiqueta: string }[] = [
  { valor: "Ordinario", etiqueta: "Ordinario (repercute IVA)" },
  { valor: "Exento", etiqueta: "Exento (art. 20)" },
  { valor: "NoSujeto", etiqueta: "No sujeto (art. 7)" },
  { valor: "InversionSujetoPasivo", etiqueta: "Inversión del sujeto pasivo (art. 84)" },
  { valor: "Importacion", etiqueta: "Importación" },
  { valor: "Intracomunitario", etiqueta: "Intracomunitario (art. 25)" },
  { valor: "Exportacion", etiqueta: "Exportación (art. 21, exenta)" },
  { valor: "Viajeros", etiqueta: "Régimen de viajeros (DIVA)" },
  { valor: "BienesUsados", etiqueta: "Bienes usados · REBU (art. 135)" },
  { valor: "AgenciasViajes", etiqueta: "Agencias de viajes (art. 141)" },
  { valor: "OroInversion", etiqueta: "Oro de inversión (art. 140 bis)" },
  { valor: "CriterioCaja", etiqueta: "Criterio de caja (repercute IVA)" },
  { valor: "AgriculturaCompensacion", etiqueta: "Agricultura · REAGP (compensación)" },
  { valor: "VentanillaUnicaOSS", etiqueta: "Ventanilla única · OSS (IVA de destino)" },
  { valor: "Igic", etiqueta: "IGIC (Canarias)" },
];

/** Las que NO llevan porcentaje desglosado (el servidor rechaza un % distinto de 0). */
const SIN_PORCENTAJE = new Set<string>([
  "Exento", "NoSujeto", "InversionSujetoPasivo", "Intracomunitario", "Exportacion",
  "Viajeros", "BienesUsados", "AgenciasViajes", "OroInversion",
]);

interface Clave { regimen: string; calificacion: string }
interface Opcion { codigo: string; nombre: string }
interface Claves {
  regimenes: Opcion[];
  regimenesIgic: Opcion[];
  calificaciones: Opcion[];
  /** Las de cada clase cuando el tipo no lleva otras. */
  clases: { clase: string; bienes: Clave; servicios: Clave }[];
}
const SIN_CLAVES: Claves = { regimenes: [], regimenesIgic: [], calificaciones: [], clases: [] };

interface TipoIva {
  id: string;
  codigo: string;
  nombre: string;
  porcentaje: number;
  recargoEquivalencia: number;
  clase: Clase;
  mencionFactura?: string | null;
  activo: boolean;
  repercute: boolean;
  claveRegimen?: string | null;
  calificacion?: string | null;
  enBienes?: Clave;
  enServicios?: Clave;
}

interface Form {
  codigo: string;
  nombre: string;
  porcentaje: number;
  recargoEquivalencia: number;
  clase: Clase;
  mencionFactura: string;
  activo: boolean;
  /** Vacías = las de la clase. */
  claveRegimen: string;
  calificacion: string;
}
const vacio: Form = { codigo: "", nombre: "", porcentaje: 0, recargoEquivalencia: 0, clase: "Ordinario", mencionFactura: "", activo: true, claveRegimen: "", calificacion: "" };

/** «01 · E5», o «01 · E5 / N2» si los servicios se declaran de otra forma. */
function comoSeDeclara(t: TipoIva) {
  if (!t.enBienes) return "";
  const { enBienes: bienes, enServicios: servicios = bienes } = t;
  const regimen = bienes.regimen === servicios.regimen ? bienes.regimen : `${bienes.regimen} / ${servicios.regimen}`;
  return `${regimen} · ${bienes.calificacion === servicios.calificacion ? bienes.calificacion : `${bienes.calificacion} / ${servicios.calificacion}`}`;
}

const juntas = (a?: string, b?: string) => (!a ? "" : ` (${a === b || !b ? a : `${a} / ${b}`})`);

/**
 * ¿Lleva porcentaje? Igual que `ClaseIva.Repercute()` del servidor: Ordinario, Importación, Criterio de
 * caja, REAGP (compensación), OSS e IGIC. Una clase que esta pantalla no conozca conserva su porcentaje y
 * decide el servidor, en vez de ponerlo a 0 sin avisar.
 */
function repercute(clase: string) {
  return !SIN_PORCENTAJE.has(clase);
}

/** Todas piden mención legal en la factura salvo el IVA ordinario, el de importación y el IGIC. */
function llevaMencion(clase: string) {
  return clase !== "Ordinario" && clase !== "Importacion" && clase !== "Igic";
}

export function TiposIva() {
  const toast = useToast();
  const [tipos, setTipos] = useState<TipoIva[] | null>(null);
  const [error, setError] = useState("");
  const [editando, setEditando] = useState<TipoIva | null>(null);
  const [creando, setCreando] = useState(false);
  const [form, setForm] = useState<Form>(vacio);
  const [claves, setClaves] = useState<Claves>(SIN_CLAVES);

  useEffect(() => {
    api.get<Claves>("/tipos-iva/claves").then((c) => setClaves({ ...SIN_CLAVES, ...c })).catch(() => setClaves(SIN_CLAVES));
  }, []);

  const cargar = useCallback(() => {
    api.get<TipoIva[]>("/tipos-iva").then(setTipos).catch((e: Error) => setError(e.message));
  }, []);

  useEffect(cargar, [cargar]);

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setCreando(true);
  }

  function abrirEdicion(t: TipoIva) {
    setForm({
      codigo: t.codigo,
      nombre: t.nombre,
      porcentaje: t.porcentaje,
      recargoEquivalencia: t.recargoEquivalencia,
      clase: t.clase,
      mencionFactura: t.mencionFactura ?? "",
      activo: t.activo,
      claveRegimen: t.claveRegimen ?? "",
      calificacion: t.calificacion ?? "",
    });
    setEditando(t);
    setCreando(true);
  }

  async function guardar() {
    // Las clases sin repercusión no llevan porcentaje.
    const porcentaje = repercute(form.clase) ? Number(form.porcentaje) || 0 : 0;
    const recargo = repercute(form.clase) && form.clase !== "Igic" ? Number(form.recargoEquivalencia) || 0 : 0;
    const cuerpo = {
      codigo: form.codigo,
      nombre: form.nombre,
      porcentaje,
      recargoEquivalencia: recargo,
      clase: form.clase,
      // Se conserva aunque el campo no se vea (B0-1: editar no borra datos).
      mencionFactura: form.mencionFactura.trim() || null,
      activo: form.activo,
      claveRegimen: form.claveRegimen || null,
      calificacion: form.calificacion || null,
    };
    try {
      if (editando) await api.put(`/tipos-iva/${editando.id}`, cuerpo);
      else await api.post("/tipos-iva", cuerpo);
      setCreando(false);
      toast("Tipo de IVA guardado.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudo guardar.", "err");
    }
  }

  async function anadirCanarias() {
    try {
      const nuevos = await api.post<TipoIva[]>("/tipos-iva/canarias");
      toast(Array.isArray(nuevos) && nuevos.length ? `${nuevos.length} tipos del IGIC añadidos.` : "Los tipos del IGIC ya estaban.", "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se pudieron añadir.", "err");
    }
  }

  const columnas: Columna<TipoIva>[] = [
    { clave: "codigo", titulo: "Código", render: (t) => <strong className="mono">{t.codigo}</strong> },
    { clave: "nombre", titulo: "Nombre", render: (t) => t.nombre },
    { clave: "pct", titulo: "%", numerica: true, valor: (t) => t.porcentaje, render: (t) => (t.repercute ? `${cantidad(t.porcentaje)}%` : "—") },
    { clave: "clase", titulo: "Clase", filtro: "opciones", render: (t) => CLASES.find((c) => c.valor === t.clase)?.etiqueta ?? t.clase },
    { clave: "declaracion", titulo: "Declaración", filtro: "opciones", render: (t) => <span className="mono">{comoSeDeclara(t)}</span>, valor: comoSeDeclara },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (t) => (t.activo ? <span className="pill">Activo</span> : <span className="muted">Inactivo</span>) },
  ];

  const porClase = claves.clases.find((c) => c.clase === form.clase);
  const regimenes = form.clase === "Igic" ? claves.regimenesIgic : claves.regimenes;

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 12 }}>
        <h1 style={{ margin: 0 }}>Tipos de IVA</h1>
        <div style={{ display: "flex", gap: 8 }}>
          {tipos && !tipos.some((t) => t.clase === "Igic") && <button className="btn small secondary" onClick={anadirCanarias}>Añadir tipos del IGIC (Canarias)</button>}
          <button className="btn small" onClick={abrirNuevo}>+ Nuevo tipo</button>
        </div>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {tipos === null && !error && <p className="muted">Cargando…</p>}

      {tipos && (
        <div className="tarjeta-lista">
          <DataTable nombres={["tipo de IVA", "tipos de IVA"]} exportarComo="tipos-iva" columnas={columnas} filas={tipos} claveFila={(t) => t.id} onFila={abrirEdicion} vacio="Sin tipos de IVA." />
        </div>
      )}

      {creando && (
        <Modal titulo={editando ? `Editar ${editando.codigo}` : "Nuevo tipo de IVA"} onGuardar={guardar} onCerrar={() => setCreando(false)}>
          <label htmlFor="t_codigo">Código</label>
          <input id="t_codigo" value={form.codigo} disabled={!!editando} onChange={(e) => setForm({ ...form, codigo: e.target.value })} />
          <label htmlFor="t_nombre">Nombre</label>
          <input id="t_nombre" value={form.nombre} onChange={(e) => setForm({ ...form, nombre: e.target.value })} />
          <label htmlFor="t_clase">Clase</label>
          <select id="t_clase" value={form.clase} onChange={(e) => setForm({ ...form, clase: e.target.value as Clase, claveRegimen: "", calificacion: "" })}>
            {CLASES.map((c) => (
              <option key={c.valor} value={c.valor}>{c.etiqueta}</option>
            ))}
            {!CLASES.some((c) => c.valor === form.clase) && <option value={form.clase}>{form.clase}</option>}
          </select>
          {repercute(form.clase) && (
            <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
              <div>
                <label htmlFor="t_pct">Porcentaje (%)</label>
                <input id="t_pct" type="number" step="0.01" min="0" value={form.porcentaje} onChange={(e) => setForm({ ...form, porcentaje: Number(e.target.value) })} />
              </div>
              {form.clase !== "Igic" && (
                <div>
                  <label htmlFor="t_rec">Recargo equiv. (%)</label>
                  <input id="t_rec" type="number" step="0.01" min="0" value={form.recargoEquivalencia} onChange={(e) => setForm({ ...form, recargoEquivalencia: Number(e.target.value) })} />
                </div>
              )}
            </div>
          )}
          {llevaMencion(form.clase) && (
            <>
              <label htmlFor="t_mencion">Mención legal en factura</label>
              <input id="t_mencion" value={form.mencionFactura} onChange={(e) => setForm({ ...form, mencionFactura: e.target.value })} />
            </>
          )}
          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: 12 }}>
            <div>
              <label htmlFor="t_regimen">Clave de régimen</label>
              <select id="t_regimen" value={form.claveRegimen} onChange={(e) => setForm({ ...form, claveRegimen: e.target.value })}>
                <option value="">Según clase{juntas(porClase?.bienes.regimen, porClase?.servicios.regimen)}</option>
                {regimenes.map((r) => <option key={r.codigo} value={r.codigo}>{r.codigo} · {r.nombre}</option>)}
                {form.claveRegimen && !regimenes.some((r) => r.codigo === form.claveRegimen) && <option value={form.claveRegimen}>{form.claveRegimen}</option>}
              </select>
            </div>
            <div>
              <label htmlFor="t_calificacion">Calificación</label>
              <select id="t_calificacion" value={form.calificacion} onChange={(e) => setForm({ ...form, calificacion: e.target.value })}>
                <option value="">Según clase{juntas(porClase?.bienes.calificacion, porClase?.servicios.calificacion)}</option>
                {claves.calificaciones.map((c) => <option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre}</option>)}
                {form.calificacion && !claves.calificaciones.some((c) => c.codigo === form.calificacion) && <option value={form.calificacion}>{form.calificacion}</option>}
              </select>
            </div>
          </div>
          {editando && (
            <label style={{ display: "flex", alignItems: "center", gap: 8, marginTop: 12 }}>
              <input type="checkbox" checked={form.activo} onChange={(e) => setForm({ ...form, activo: e.target.checked })} />
              Activo
            </label>
          )}
        </Modal>
      )}
    </div>
  );
}
