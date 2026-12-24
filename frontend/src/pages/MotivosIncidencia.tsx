import { useMemo, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { DataTable, type Columna } from "../components/DataTable";
import { Campo } from "../components/Ficha";
import { Modal } from "../components/Modal";
import { api } from "../lib/cliente";
import { DESTINOS, nombreDestino, useMotivosIncidencia, type DestinoDevolucion, type MotivoIncidencia } from "../lib/devolucionesVenta";
import { COMPENSACIONES, nombreCompensacion, type Compensacion } from "../lib/reclamacionesVenta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

const NUEVO: Omit<MotivoIncidencia, "id"> = { codigo: "", nombre: "", paraDevoluciones: true, paraReclamaciones: false, destino: "Almacen", esDeEnvases: false, pideExplicacion: false, esFalta: false, compensacion: null, activo: true };
const usos = (m: MotivoIncidencia) => [m.paraDevoluciones && "Devoluciones", m.paraReclamaciones && "Reclamaciones"].filter(Boolean).join(", ");

/** Por qué devuelven y por qué reclaman los clientes, y qué se hace con lo que vuelve por cada motivo. */
export function MotivosIncidencia() {
  const toast = useToast();
  const [motivos, releer] = useMotivosIncidencia();
  const [editando, setEditando] = useState<MotivoIncidencia | null | undefined>(undefined);
  const [verBajas, setVerBajas] = useState(false);
  const puede = sesion.tienePermiso("factura.emitir");
  const bajas = motivos.filter((m) => !m.activo).length;
  const filas = useMemo(() => motivos.filter((m) => verBajas || m.activo), [motivos, verBajas]);

  const columnas: Columna<MotivoIncidencia>[] = [
    { clave: "codigo", titulo: "Código", render: (m) => <span className="mono">{m.codigo}</span> },
    { clave: "nombre", titulo: "Motivo", valor: (m) => m.nombre, render: (m) => <><strong>{m.nombre}</strong>{!m.activo && <span className="pill err marca-baja">De baja</span>}</> },
    { clave: "usos", titulo: "Se usa en", filtro: "opciones", render: usos },
    { clave: "destino", titulo: "Qué se hace con ello", filtro: "opciones", render: (m) => (m.paraDevoluciones ? nombreDestino(m.destino) : "") },
    { clave: "compensacion", titulo: "Si reclaman, se propone", filtro: "opciones", render: (m) => (m.paraReclamaciones && m.compensacion && m.compensacion !== "Nada" ? nombreCompensacion(m.compensacion) : "") },
    { clave: "envases", titulo: "Son envases", filtro: "opciones", render: (m) => (m.esDeEnvases ? "Sí" : "No") },
    { clave: "explicacion", titulo: "Pide explicación", filtro: "opciones", render: (m) => (m.pideExplicacion ? "Sí" : "No") },
  ];

  function hecho(mensaje: string) {
    toast(mensaje, "ok");
    setEditando(undefined);
    releer();
  }

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Motivos de devolución y reclamación</h1>
        <div className="acciones-lista">
          {(bajas > 0 || verBajas) && (
            <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
              {verBajas ? "Mostrando los de baja" : "Incluir los de baja"} <span className="cuenta">{bajas}</span>
            </button>
          )}
          {puede && <button type="button" className="btn small" onClick={() => setEditando(null)}>+ Nuevo motivo</button>}
        </div>
      </div>
      <div className="tarjeta-lista">
        <DataTable nombres={["motivo", "motivos"]} exportarComo="motivos-incidencia" columnas={columnas} filas={filas} claveFila={(m) => m.id} onFila={puede ? setEditando : undefined} vacio="No hay motivos." />
      </div>
      {editando !== undefined && <EditarMotivo motivo={editando} onCerrar={() => setEditando(undefined)} onHecho={hecho} />}
    </div>
  );
}

function EditarMotivo({ motivo, onCerrar, onHecho }: { motivo: MotivoIncidencia | null; onCerrar: () => void; onHecho: (mensaje: string) => void }) {
  const [form, setForm] = useState<Omit<MotivoIncidencia, "id">>(motivo ?? NUEVO);
  const [eliminando, setEliminando] = useState(false);
  const poner = (cambio: Partial<typeof form>) => setForm((f) => ({ ...f, ...cambio }));
  const casilla = (campo: "paraDevoluciones" | "paraReclamaciones" | "esDeEnvases" | "esFalta" | "pideExplicacion" | "activo", texto: string) => (
    <label key={campo} className="casilla"><input type="checkbox" checked={!!form[campo]} onChange={(e) => poner({ [campo]: e.target.checked })} /> {texto}</label>
  );

  async function guardar() {
    const cuerpo = { ...form, codigo: form.codigo.trim(), nombre: form.nombre.trim(), esDeEnvases: form.paraDevoluciones && form.esDeEnvases, esFalta: form.paraReclamaciones && !!form.esFalta, compensacion: form.paraReclamaciones ? form.compensacion ?? null : null };
    if (motivo) await api.put(`/motivos-incidencia/${motivo.id}`, cuerpo);
    else await api.post("/motivos-incidencia", cuerpo);
    onHecho(motivo ? "Motivo guardado." : `Motivo «${cuerpo.nombre}» dado de alta.`);
  }
  async function eliminar() {
    await api.del(`/motivos-incidencia/${motivo?.id}`);
    onHecho(`Motivo «${motivo?.nombre}» eliminado.`);
  }

  if (eliminando) {
    return (
      <Confirmacion titulo={`Eliminar «${motivo?.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setEliminando(false)}>
        Solo se puede si no está en ningún documento. Si lo está, dalo de baja y dejará de ofrecerse.
      </Confirmacion>
    );
  }
  return (
    <Modal titulo={motivo ? motivo.nombre : "Nuevo motivo"} ancho={620} onCerrar={onCerrar} onGuardar={guardar}>
      <div className="rejilla">
        <Campo etiqueta="Código" id="mi_codigo"><input id="mi_codigo" className="mono" maxLength={10} value={form.codigo} onChange={(e) => poner({ codigo: e.target.value })} /></Campo>
        <Campo etiqueta="Nombre" id="mi_nombre" ancho={4}><input id="mi_nombre" maxLength={80} value={form.nombre} onChange={(e) => poner({ nombre: e.target.value })} /></Campo>
        <fieldset className="campo ancho-6 grupo-casillas">
          <legend>Se usa en</legend>
          {casilla("paraDevoluciones", "Devoluciones")}
          {casilla("paraReclamaciones", "Reclamaciones")}
        </fieldset>
      </div>
      {form.paraDevoluciones && (
        <fieldset className="elegir-destino grupo-casillas">
          <legend>Qué se hace con lo que vuelve</legend>
          {DESTINOS.map((d) => (
            <label key={d.valor} className="casilla">
              <input type="radio" name="mi_destino" checked={form.destino === d.valor} onChange={() => poner({ destino: d.valor as DestinoDevolucion })} />
              <span>{d.nombre}<span className="dato-menor">{d.detalle}.</span></span>
            </label>
          ))}
        </fieldset>
      )}
      {form.paraDevoluciones && casilla("esDeEnvases", "Lo que vuelve son envases o embalajes, no la mercancía")}
      {form.paraReclamaciones && (
        <div className="rejilla">
          <Campo etiqueta="Si reclaman por él, se propone" id="mi_compensacion" ancho={4}>
            <select id="mi_compensacion" value={form.compensacion ?? ""} onChange={(e) => poner({ compensacion: (e.target.value || null) as Compensacion | null })}>
              <option value="">Nada: que lo decida quien conteste</option>
              {COMPENSACIONES.filter((c) => c.valor !== "Nada").map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
            </select>
          </Campo>
        </div>
      )}
      {form.paraReclamaciones && casilla("esFalta", "Es porque no les llegó: no hay nada que devolver")}
      {casilla("pideExplicacion", "Hay que explicar qué ha pasado")}
      {motivo && casilla("activo", "Se ofrece en los documentos nuevos")}
      {motivo && <button type="button" className="btn small terciario peligro" onClick={() => setEliminando(true)}>Eliminar el motivo</button>}
    </Modal>
  );
}
