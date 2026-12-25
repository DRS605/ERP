import { useEffect, useMemo, useRef, useState } from "react";
import { AsignacionDisenos } from "../components/AsignacionDisenos";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { DisenadorImpreso } from "../components/DisenadorImpreso";
import { GaleriaImagenes, useImagenes } from "../components/DialogosDiseno";
import { Campo } from "../components/Ficha";
import { Modal } from "../components/Modal";
import { api } from "../lib/cliente";
import { ESTANDAR, IMPRESOS, impreso, useDisenos, type AsignacionDiseno, type DisenoResumen, type FichaDiseno, type TipoImpreso } from "../lib/disenosImpresos";
import { fechaHora } from "../lib/format";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

/** A qué se aplica un diseño, en una celda. */
export function aplicacion(asignaciones: AsignacionDiseno[]): string {
  const suyas = asignaciones.slice(0, 2).map((a) => (a.ambito === "Empresa" ? "General" : a.ambito === "Serie" ? `Serie ${a.serie}` : a.cliente ?? a.proveedor ?? a.ambito));
  return [...suyas, asignaciones.length > 2 && `${asignaciones.length - 2} más`].filter(Boolean).join(", ");
}

/** Los diseños con los que se imprimen los documentos de venta. Cada uno se abre en el diseñador, a página completa (/disenos-impresos/{id}). */
export function DisenosImpresos() {
  const toast = useToast();
  const { disenos, releer } = useDisenos();
  const [ver, setVer] = useState<"disenos" | "asignacion" | "imagenes">("disenos");
  const [creando, setCreando] = useState(false);
  const fichero = useRef<HTMLInputElement>(null);
  const disena = sesion.tienePermiso("impreso.disenar");
  const { ficha, abrir, cerrar, ruta } = useFichaDeLista<DisenoResumen>(disenos, { cargar: (id) => api.get<FichaDiseno>(`/disenos-impresos/${id}`).then((f) => f.datos), alFallar: (m) => toast(m, "err") });

  const columnas: Columna<DisenoResumen>[] = [
    { clave: "documento", titulo: "Documento", filtro: "opciones", valor: (d) => impreso(d.tipo).nombre, render: (d) => impreso(d.tipo).nombre },
    { clave: "nombre", titulo: "Diseño", valor: (d) => d.nombre, render: (d) => <strong>{d.nombre}</strong> },
    { clave: "aplicacion", titulo: "Aplicación", valor: (d) => aplicacion(d.asignaciones), render: (d) => aplicacion(d.asignaciones) },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (d) => (d.correcto ? "Correcto" : "Con errores"), render: (d) => <span className={d.correcto ? "pill ok" : "pill err"}>{d.correcto ? "Correcto" : "Con errores"}</span> },
    { clave: "version", titulo: "Versión", numerica: true, valor: (d) => d.version, render: (d) => d.version },
    { clave: "modificado", titulo: "Modificado", valor: (d) => d.actualizadoEn, render: (d) => fechaHora(d.actualizadoEn) },
    { clave: "usuario", titulo: "Usuario", valor: (d) => d.cambiadoPor ?? "", render: (d) => d.cambiadoPor },
  ];
  const tabla = useTabla(columnas, disenos ?? []);

  async function abrirPorId(id: string) {
    await releer();
    abrir(await api.get<FichaDiseno>(`/disenos-impresos/${id}`).then((f) => f.datos));
  }
  async function importar(f: File | undefined) {
    if (!f) return;
    try {
      const traido = await api.post<FichaDiseno>("/disenos-impresos/importar", JSON.parse(await f.text()));
      toast(traido.datos.correcto ? `Diseño «${traido.datos.nombre}» importado.` : `Diseño «${traido.datos.nombre}» importado, pendiente de corregir.`, "ok");
      await releer();
    } catch (e) {
      toast(e instanceof SyntaxError ? "El fichero no contiene un diseño de impreso." : e instanceof Error ? e.message : "No se ha podido.", "err");
    }
    if (fichero.current) fichero.current.value = "";
  }

  const pestana = (id: typeof ver, texto: string) => <button type="button" aria-pressed={ver === id} className={ver === id ? "activo" : undefined} onClick={() => setVer(id)}>{texto}</button>;
  return (
    <>
      <RutaFicha base="/disenos-impresos" {...ruta} />
      {ficha?.registro ? (
        <CargarDiseno key={ficha.apertura} id={ficha.registro.id} disenos={disenos ?? []} onCerrar={() => { cerrar(); void releer(); }} onCambio={() => void releer()} onOtro={(id) => void abrirPorId(id)} />
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Diseño de impresos</h1>
            {disena && ver === "disenos" && (
              <div className="acciones-lista">
                <button type="button" className="btn small secondary" onClick={() => fichero.current?.click()}>Importar</button>
                <input ref={fichero} type="file" accept=".json,application/json" hidden aria-label="Fichero del diseño" onChange={(e) => void importar(e.target.files?.[0])} />
                <button type="button" className="btn small" onClick={() => setCreando(true)}>+ Nuevo diseño</button>
              </div>
            )}
          </div>
          {disena && <div className="segmentado" role="group" aria-label="Apartado">{pestana("disenos", "Diseños")}{pestana("asignacion", "Asignación")}{pestana("imagenes", "Imágenes")}</div>}
          {disenos === null && <p className="muted">Cargando…</p>}
          {disenos && ver === "disenos" && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["diseño", "diseños"]} exportarComo="disenos-impresos" claveFila={(d) => d.id} onFila={disena ? (d) => abrir(d) : undefined} vacio="Sin diseños propios. Los documentos se imprimen con el diseño estándar." />
            </div>
          )}
          {disenos && ver === "asignacion" && <div className="tarjeta-lista tarjeta-suelta"><AsignacionDisenos disenos={disenos} onCambio={() => void releer()} /></div>}
          {ver === "imagenes" && <Imagenes />}
        </div>
      )}
      {(creando || ficha?.registro === null) && (
        <NuevoDiseno disenos={disenos ?? []} onCerrar={() => { setCreando(false); if (ficha) cerrar(); }} onCreado={async (id) => { setCreando(false); await abrirPorId(id); }} />
      )}
    </>
  );
}

function Imagenes() {
  const { imagenes, releer } = useImagenes();
  return <div className="tarjeta-lista tarjeta-suelta">{imagenes === null ? <p className="muted">Cargando…</p> : <GaleriaImagenes imagenes={imagenes} onCambio={releer} />}</div>;
}

/** El diseño entero se pide al abrirlo. */
function CargarDiseno({ id, ...resto }: { id: string; disenos: DisenoResumen[]; onCerrar: () => void; onCambio: () => void; onOtro: (id: string) => void }) {
  const [ficha, setFicha] = useState<FichaDiseno | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api.get<FichaDiseno>(`/disenos-impresos/${id}`).then(setFicha).catch((e: Error) => setError(e.message)); }, [id]);
  return ficha ? <DisenadorImpreso ficha={ficha} {...resto} /> : error ? <p className="aviso error" role="alert">{error}</p> : <p className="muted">Cargando…</p>;
}

/** De qué documento es y de cuál se parte: del estándar o de otro de la empresa. */
function NuevoDiseno({ disenos, onCerrar, onCreado }: { disenos: DisenoResumen[]; onCerrar: () => void; onCreado: (id: string) => Promise<void> }) {
  const [tipo, setTipo] = useState<TipoImpreso>("Factura");
  const [nombre, setNombre] = useState("");
  const [base, setBase] = useState<string>(ESTANDAR);
  const suyos = useMemo(() => disenos.filter((d) => d.tipo === tipo), [disenos, tipo]);
  return (
    <Modal titulo="Nuevo diseño" textoGuardar="Crear" onCerrar={onCerrar}
      onGuardar={async () => {
        if (!nombre.trim()) throw new Error("El diseño necesita un nombre.");
        const nuevo = await api.post<FichaDiseno>("/disenos-impresos", { tipo, nombre: nombre.trim(), copiaDe: base === ESTANDAR ? null : base });
        await onCreado(nuevo.datos.id);
      }}>
      <div className="rejilla">
        <Campo etiqueta="Documento" id="nd_tipo" ancho={3}><select id="nd_tipo" value={tipo} onChange={(e) => { setTipo(e.target.value as TipoImpreso); setBase(ESTANDAR); }}>{IMPRESOS.map((i) => <option key={i.tipo} value={i.tipo}>{i.nombre}</option>)}</select></Campo>
        <Campo etiqueta="Diseño de partida" id="nd_base" ancho={3}><select id="nd_base" value={base} onChange={(e) => setBase(e.target.value)}><option value={ESTANDAR}>Estándar</option>{suyos.map((d) => <option key={d.id} value={d.id}>{d.nombre}</option>)}</select></Campo>
        <Campo etiqueta="Nombre" id="nd_nombre" ancho={6} obligatorio><input id="nd_nombre" autoFocus maxLength={80} value={nombre} onChange={(e) => setNombre(e.target.value)} /></Campo>
      </div>
    </Modal>
  );
}
