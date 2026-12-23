import { useMemo, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { DataTable, type Columna } from "../components/DataTable";
import { Campo } from "../components/Ficha";
import { Modal } from "../components/Modal";
import { api } from "../lib/cliente";
import { CLASES_MOTIVO, nombreClaseMotivo, TIPOS_DOCUMENTO, useMotivosAlmacen, type ClaseMotivo, type MotivoAlmacen } from "../lib/documentosAlmacen";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

const NUEVO: Omit<MotivoAlmacen, "id"> = {
  codigo: "", nombre: "", clase: "General", paraEntradas: false, paraSalidas: true, paraRegularizaciones: false, paraConsumos: false, paraTraspasos: false, pideExplicacion: false, activo: true,
};
const usos = (m: MotivoAlmacen) => TIPOS_DOCUMENTO.filter((t) => m[t.uso]).map((t) => t.plural).join(", ");

/** Por qué se mueve la mercancía sin comprarla ni venderla: los motivos que se eligen en los documentos de almacén. */
export function MotivosAlmacen() {
  const toast = useToast();
  const [motivos, releer] = useMotivosAlmacen();
  const [editando, setEditando] = useState<MotivoAlmacen | null | undefined>(undefined);
  const [verBajas, setVerBajas] = useState(false);
  const puede = sesion.tienePermiso("inventario.gestionar");
  const bajas = motivos.filter((m) => !m.activo).length;
  const filas = useMemo(() => motivos.filter((m) => verBajas || m.activo), [motivos, verBajas]);

  const columnas: Columna<MotivoAlmacen>[] = [
    { clave: "codigo", titulo: "Código", render: (m) => <span className="mono">{m.codigo}</span> },
    { clave: "nombre", titulo: "Motivo", valor: (m) => m.nombre, render: (m) => <><strong>{m.nombre}</strong>{!m.activo && <span className="pill err marca-baja">De baja</span>}</> },
    { clave: "clase", titulo: "Clase", filtro: "opciones", render: (m) => nombreClaseMotivo(m.clase) },
    { clave: "usos", titulo: "Se usa en", render: usos },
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
        <h1>Motivos de almacén</h1>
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
        <DataTable nombres={["motivo", "motivos"]} exportarComo="motivos-almacen" columnas={columnas} filas={filas} claveFila={(m) => m.id} onFila={puede ? setEditando : undefined} vacio="No hay motivos." />
      </div>
      {editando !== undefined && <EditarMotivo motivo={editando} onCerrar={() => setEditando(undefined)} onHecho={hecho} />}
    </div>
  );
}

function EditarMotivo({ motivo, onCerrar, onHecho }: { motivo: MotivoAlmacen | null; onCerrar: () => void; onHecho: (mensaje: string) => void }) {
  const [form, setForm] = useState<Omit<MotivoAlmacen, "id">>(motivo ?? NUEVO);
  const [eliminando, setEliminando] = useState(false);
  const poner = (cambio: Partial<typeof form>) => setForm((f) => ({ ...f, ...cambio }));
  const casilla = (campo: "paraEntradas" | "paraSalidas" | "paraRegularizaciones" | "paraConsumos" | "paraTraspasos" | "pideExplicacion" | "activo", texto: string) => (
    <label key={campo} className="casilla"><input type="checkbox" checked={form[campo]} onChange={(e) => poner({ [campo]: e.target.checked })} /> {texto}</label>
  );

  async function guardar() {
    const cuerpo = { ...form, codigo: form.codigo.trim(), nombre: form.nombre.trim() };
    if (motivo) await api.put(`/inventario/motivos/${motivo.id}`, cuerpo);
    else await api.post("/inventario/motivos", cuerpo);
    onHecho(motivo ? "Motivo guardado." : `Motivo «${cuerpo.nombre}» dado de alta.`);
  }
  async function eliminar() {
    await api.del(`/inventario/motivos/${motivo?.id}`);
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
        <Campo etiqueta="Código" id="mo_codigo"><input id="mo_codigo" className="mono" maxLength={10} value={form.codigo} onChange={(e) => poner({ codigo: e.target.value })} /></Campo>
        <Campo etiqueta="Nombre" id="mo_nombre" ancho={4}><input id="mo_nombre" maxLength={80} value={form.nombre} onChange={(e) => poner({ nombre: e.target.value })} /></Campo>
        <Campo etiqueta="Clase" id="mo_clase" ancho={3}>
          <select id="mo_clase" value={form.clase} onChange={(e) => poner({ clase: e.target.value as ClaseMotivo })}>
            {CLASES_MOTIVO.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
          </select>
        </Campo>
        <fieldset className="campo ancho-6 grupo-casillas">
          <legend>Se usa en</legend>
          {TIPOS_DOCUMENTO.map((t) => casilla(t.uso, t.plural))}
        </fieldset>
        <div className="campo ancho-6 campo-casilla">{casilla("pideExplicacion", "El documento tiene que explicarlo en sus observaciones")}</div>
        {motivo && <div className="campo ancho-6 campo-casilla">{casilla("activo", "Se ofrece en los documentos nuevos")}</div>}
      </div>
      {motivo && <button type="button" className="btn small terciario peligro" onClick={() => setEliminando(true)}>Eliminar el motivo</button>}
    </Modal>
  );
}
