import { useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { SeccionRegistro } from "../components/BajaTercero";
import { ArticulosDeMarca, useAccionesMarca } from "../components/MaestroMarcas";
import { cuerpoMarca, formularioMarca, useFabricantes, type Marca } from "../lib/marcas";

interface Props {
  /** La marca a editar; null para darla de alta. */
  marca: Marca | null;
  onCerrar: () => void;
  /** Guardada, eliminada o unificada: la ficha se cierra; la marca como quedó y el mensaje para el usuario. */
  onGuardado: (marca: Marca | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (baja): hay que refrescar la lista. */
  onCambio: () => void;
  pestana?: string;
}

const VACIA: Marca = { id: "", nombre: "", sinonimos: null, fabricanteId: null, fabricante: null, propia: false, web: null, observaciones: null, activa: true, articulos: 0 };

/** Ficha de una marca: cómo se escribe, quién la fabrica y los artículos que la llevan. */
export function FichaMarca({ marca, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [editando, setEditando] = useState<Marca | null>(marca);
  const [form, setForm] = useState(() => formularioMarca(marca));
  const fabricantes = useFabricantes() ?? [];
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  const set = <K extends keyof typeof form>(campo: K, valor: (typeof form)[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const { botones, dialogo } = useAccionesMarca<Marca>({
    que: "marca", registro: editando ?? VACIA, activo: editando?.activa ?? true,
    onActualizado: (m) => { setEditando(m); onCambio(); },
    onTerminado: onGuardado,
  });

  async function guardar() {
    try {
      const datos = cuerpoMarca(form);
      const guardada = editando ? await api.put<Marca>(`/marcas/${editando.id}`, datos) : await api.post<Marca>("/marcas", datos);
      onGuardado(guardada ?? editando ?? undefined, editando ? "Marca guardada." : `Marca «${datos.nombre}» dada de alta.`);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  const n = editando?.articulos ?? 0;
  const cambiaNombre = !!editando && n > 0 && form.nombre.trim() !== "" && form.nombre.trim() !== editando.nombre;
  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Nombre" id="mc_nombre" ancho={3} obligatorio>
            <input id="mc_nombre" maxLength={80} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="Fabricante" id="mc_fabricante" ancho={3}>
            <SelectorMaestro id="mc_fabricante" valor={form.fabricanteId} onCambio={(v) => set("fabricanteId", v)} vacioTexto="Sin indicar"
              opciones={fabricantes.map((f) => ({ id: f.id, nombre: f.nombre, activo: f.activo }))} />
          </Campo>
          {cambiaNombre && <p className="nota-campo nota-fila" role="note">Al guardar, cambia también en {n === 1 ? "su artículo" : `sus ${n} artículos`}.</p>}
          <Campo etiqueta="Otras formas de escribirla, separadas por comas" id="mc_sinonimos" ancho={6}>
            <input id="mc_sinonimos" maxLength={300} value={form.sinonimos} onChange={(e) => set("sinonimos", e.target.value)} />
          </Campo>
          <Campo etiqueta="Web" id="mc_web" ancho={3}>
            <input id="mc_web" value={form.web} onChange={(e) => set("web", e.target.value)} />
          </Campo>
          <div className="campo campo-casilla ancho-3">
            <label className="casilla" htmlFor="mc_propia">
              <input id="mc_propia" type="checkbox" checked={form.propia} onChange={(e) => set("propia", e.target.checked)} />
              Marca propia
            </label>
          </div>
          <Campo etiqueta="Observaciones" id="mc_obs" ancho={6}>
            <textarea id="mc_obs" rows={3} maxLength={1000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={{ ...editando, activo: editando.activa }} prefijo="mc" />}
        </div>
      ),
    },
    ...(editando ? [{ id: "articulos", titulo: `Artículos${n ? ` (${n})` : ""}`, contenido: <ArticulosDeMarca que="marca" id={editando.id} /> }] : []),
  ];

  return (
    <>
      <Ficha titulo={editando ? editando.nombre : "Nueva marca"} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} soloLectura={!puedeEditar}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined}
        subtitulo={editando ? (
          <>
            {editando.fabricante && <span>{editando.fabricante}</span>}
            {editando.propia && <span className="pill">Propia</span>}
            {!editando.activa && <span className="pill err">De baja</span>}
          </>
        ) : undefined}
        acciones={editando && puedeEditar ? botones : undefined} />
      {editando && dialogo}
    </>
  );
}
