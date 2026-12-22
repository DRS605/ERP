import { useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { SeccionRegistro } from "../components/BajaTercero";
import { SelectorPais } from "../components/IdentidadFiscal";
import { ArticulosDeMarca, useAccionesMarca } from "../components/MaestroMarcas";
import { provinciaAlCambiarCp } from "../lib/provincias";
import { cuerpoFabricante, formularioFabricante, fueraDeLaUe, type Fabricante, type FormularioFabricante } from "../lib/marcas";

interface Props {
  /** El fabricante a editar; null para darlo de alta. */
  fabricante: Fabricante | null;
  onCerrar: () => void;
  /** Guardado, eliminado o unificado: la ficha se cierra; el fabricante como quedó y el mensaje para el usuario. */
  onGuardado: (fabricante: Fabricante | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (baja): hay que refrescar la lista. */
  onCambio: () => void;
  pestana?: string;
}

const VACIO: Fabricante = {
  id: "", nombre: "", sinonimos: null, nif: null, direccion: null, codigoPostal: null, poblacion: null, provincia: null, pais: null, telefono: null, email: null, web: null,
  fueraDeLaUe: false, responsableNombre: null, responsableDireccion: null, responsableEmail: null, observaciones: null, datosPendientes: [], activo: true, articulos: 0, marcas: [],
};

const enumerar = (l: string[]) => (l.length < 2 ? l.join("") : `${l.slice(0, -1).join(", ")} y ${l[l.length - 1]}`);

/**
 * Ficha de un fabricante: identificación, dirección y contacto, el responsable en la UE si está fuera de ella y sus artículos.
 * Dice qué le falta para poder ofrecer sus productos a distancia.
 */
export function FichaFabricante({ fabricante, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [editando, setEditando] = useState<Fabricante | null>(fabricante);
  const [form, setForm] = useState<FormularioFabricante>(() => formularioFabricante(fabricante));
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  const marcas = editando?.marcas ?? [];
  const { botones, dialogo } = useAccionesMarca<Fabricante>({
    que: "fabricante", registro: editando ?? VACIO, activo: editando?.activo ?? true,
    enUso: marcas.length === 0 ? undefined : marcas.length === 1 ? `Es el de la marca ${marcas[0]}.` : `Es el de las marcas ${enumerar(marcas)}.`,
    onActualizado: (f) => { setEditando(f); onCambio(); },
    onTerminado: onGuardado,
  });

  async function guardar() {
    try {
      const datos = cuerpoFabricante(form);
      const guardado = editando ? await api.put<Fabricante>(`/fabricantes/${editando.id}`, datos) : await api.post<Fabricante>("/fabricantes", datos);
      onGuardado(guardado ?? editando ?? undefined, editando ? "Fabricante guardado." : `Fabricante «${datos.nombre}» dado de alta.`);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  const texto = (campo: keyof FormularioFabricante, etiqueta: string, ancho: 1 | 2 | 3 | 4 | 6, maximo: number) => (
    <Campo etiqueta={etiqueta} id={`fb_${campo}`} ancho={ancho} obligatorio={campo === "nombre"}>
      <input id={`fb_${campo}`} maxLength={maximo} value={form[campo]} onChange={(e) => setForm((f) => ({ ...f, [campo]: e.target.value }))} />
    </Campo>
  );
  const n = editando?.articulos ?? 0;
  const cambiaNombre = !!editando && n > 0 && form.nombre.trim() !== "" && form.nombre.trim() !== editando.nombre;
  const conResponsable = fueraDeLaUe(form.pais) || !!(form.responsableNombre || form.responsableDireccion || form.responsableEmail);
  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          {editando && editando.datosPendientes.length > 0 && (
            <p className="nota-campo nota-fila" role="note">Para vender sus artículos a distancia falta: {enumerar(editando.datosPendientes)}.</p>
          )}
          {texto("nombre", "Nombre", 4, 120)}
          {texto("nif", "NIF", 2, 25)}
          {cambiaNombre && <p className="nota-campo nota-fila" role="note">Al guardar, cambia también en {n === 1 ? "su artículo" : `sus ${n} artículos`}.</p>}
          {texto("sinonimos", "Otras formas de escribirlo, separadas por comas", 6, 300)}
          <h3 className="seccion-ficha">Dirección</h3>
          <Campo etiqueta="País" id="fb_pais" ancho={2}>
            <SelectorPais id="fb_pais" valor={form.pais} sinPais onCambio={(v) => setForm((f) => ({ ...f, pais: v }))} />
          </Campo>
          {texto("direccion", "Dirección", 4, 200)}
          <Campo etiqueta="Código postal" id="fb_codigoPostal" ancho={1}>
            <input id="fb_codigoPostal" maxLength={12} value={form.codigoPostal}
              onChange={(e) => {
                const cp = e.target.value;
                setForm((f) => ({ ...f, codigoPostal: cp, provincia: f.pais === "ES" ? provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) : f.provincia }));
              }} />
          </Campo>
          {texto("poblacion", "Población", 3, 100)}
          {texto("provincia", form.pais === "ES" ? "Provincia" : "Provincia o región", 2, 100)}
          <h3 className="seccion-ficha">Contacto</h3>
          {texto("telefono", "Teléfono", 2, 30)}
          {texto("email", "Email", 2, 200)}
          {texto("web", "Web", 2, 200)}
          {conResponsable && (
            <>
              <h3 className="seccion-ficha">Responsable en la UE</h3>
              {texto("responsableNombre", "Nombre", 3, 120)}
              {texto("responsableEmail", "Email del responsable", 3, 200)}
              {texto("responsableDireccion", "Dirección del responsable", 6, 200)}
            </>
          )}
          <h3 className="seccion-ficha">Notas</h3>
          <Campo etiqueta="Observaciones" id="fb_obs" ancho={6}>
            <textarea id="fb_obs" rows={3} maxLength={1000} value={form.observaciones} onChange={(e) => setForm((f) => ({ ...f, observaciones: e.target.value }))} />
          </Campo>
          {editando && <SeccionRegistro tercero={editando} prefijo="fb" />}
        </div>
      ),
    },
    ...(editando ? [{ id: "articulos", titulo: `Artículos${n ? ` (${n})` : ""}`, contenido: <ArticulosDeMarca que="fabricante" id={editando.id} /> }] : []),
  ];

  return (
    <>
      <Ficha titulo={editando ? editando.nombre : "Nuevo fabricante"} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} soloLectura={!puedeEditar}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined}
        subtitulo={editando ? (
          <>
            {marcas.length > 0 && <span>{marcas.length > 4 ? `${marcas.length} marcas` : marcas.join(", ")}</span>}
            {!editando.activo && <span className="pill err">De baja</span>}
          </>
        ) : undefined}
        acciones={editando && puedeEditar ? botones : undefined} />
      {editando && dialogo}
    </>
  );
}
