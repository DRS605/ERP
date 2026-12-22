import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import {
  cantidadCon, cuerpoUnidad, formularioUnidadDe, formularioUnidadVacio, MAGNITUDES, nombreMagnitud, referenciaMagnitud, usoEnArticulo,
  type FormularioUnidad, type MagnitudUnidad, type UnidadMedida, type UsoUnidad,
} from "../lib/unidades";

interface Props {
  /** La unidad a editar; null para darla de alta. */
  unidad: UnidadMedida | null;
  onCerrar: () => void;
  /** Guardada, eliminada o unificada: la ficha se cierra; la unidad como quedó y el mensaje para el usuario. */
  onGuardado: (unidad: UnidadMedida | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (baja, restablecer): hay que refrescar la lista. */
  onCambio: () => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

/**
 * Ficha de una unidad de medida: su código, cómo se escribe, qué mide y a cuánto equivale, su código EDI y los artículos
 * que la usan. Las de la lista estándar se pueden corregir y restablecer; una propia repetida se unifica con otra.
 */
export function FichaUnidadMedida({ unidad, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [editando, setEditando] = useState<UnidadMedida | null>(unidad);
  const [form, setForm] = useState<FormularioUnidad>(() => (unidad ? formularioUnidadDe(unidad) : formularioUnidadVacio()));
  const [uso, setUso] = useState<UsoUnidad | null>(null);
  const [errorUso, setErrorUso] = useState("");
  const [dialogo, setDialogo] = useState<"eliminar" | "baja" | "restablecer" | "unificar" | null>(null);
  const [otras, setOtras] = useState<UnidadMedida[]>([]);
  const [destino, setDestino] = useState("");
  const puedeEditar = sesion.tienePermiso("producto.gestionar");

  const id = editando?.id;
  const cargarUso = useCallback(() => {
    if (!id) return;
    api.get<UsoUnidad>(`/unidades-medida/${id}/uso`).then((u) => setUso(u ?? { total: 0, articulos: [] })).catch((e: Error) => setErrorUso(e.message));
  }, [id]);
  useEffect(cargarUso, [cargarUso]);
  useEffect(() => {
    if (dialogo !== "unificar") return;
    api.get<UnidadMedida[]>("/unidades-medida?soloActivas=true").then((l) => setOtras((l ?? []).filter((u) => u.id !== id))).catch(() => setOtras([]));
  }, [dialogo, id]);

  const set = <K extends keyof FormularioUnidad>(campo: K, valor: FormularioUnidad[K]) => setForm((f) => ({ ...f, [campo]: valor }));

  async function guardar() {
    let datos: ReturnType<typeof cuerpoUnidad>;
    try {
      datos = cuerpoUnidad(form);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "Revisa los datos.", "datos");
    }
    try {
      const guardada = editando
        ? await api.put<UnidadMedida>(`/unidades-medida/${editando.id}`, datos)
        : await api.post<UnidadMedida>("/unidades-medida", datos);
      onGuardado(guardada ?? editando ?? undefined, editando ? "Unidad guardada." : `Unidad «${datos.codigo}» dada de alta.`);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  /** Baja, alta o restablecer: queda hecho al momento, con la ficha abierta. */
  async function aplicar(accion: "baja" | "reactivar" | "restablecer") {
    if (!editando) return;
    const actualizada = await api.post<UnidadMedida>(`/unidades-medida/${editando.id}/${accion}`, {});
    if (actualizada) {
      setEditando(actualizada);
      if (accion === "restablecer") setForm(formularioUnidadDe(actualizada));
    }
    setDialogo(null);
    onCambio();
  }

  async function eliminar() {
    if (!editando) return;
    await api.del(`/unidades-medida/${editando.id}`);
    setDialogo(null);
    onGuardado(undefined, `Unidad «${editando.codigo}» eliminada.`);
  }

  async function unificar() {
    if (!editando) return;
    const otra = otras.find((u) => u.id === destino);
    if (!otra) throw new Error("Elige la unidad con la que se unifica.");
    const quedo = await api.post<UnidadMedida>(`/unidades-medida/${editando.id}/unificar/${otra.id}`, {});
    setDialogo(null);
    onGuardado(quedo ?? otra, `«${editando.codigo}» unificada con «${otra.codigo}».`);
  }

  const total = uso?.total ?? editando?.articulos ?? 0;
  const familiasConElla = uso?.familias ?? [];
  const enArticulos = total === 1 ? "1 artículo" : `${total} artículos`;
  const estandar = !!editando?.estandar;
  const referencia = referenciaMagnitud(form.magnitud);
  const cambiaCodigo = !!editando && form.codigo.trim() !== "" && form.codigo.trim() !== editando.codigo;

  const subtitulo = editando ? (
    <>
      <span className="mono">{editando.codigo}</span>
      <span>· {nombreMagnitud(editando.magnitud)}</span>
      <span>· {estandar ? "Lista estándar" : "Propia"}</span>
      {editando.porDefecto && <span className="pill">De los artículos nuevos</span>}
      {editando.cambiadaRespectoDeLaLista && <span className="pill warn">Cambiada respecto de la lista</span>}
      {!editando.activa && <span className="pill err">De baja</span>}
    </>
  ) : undefined;

  const acciones = editando && puedeEditar ? (
    <>
      {editando.cambiadaRespectoDeLaLista && (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("restablecer")}>Restablecer</button>
      )}
      {!estandar && <button type="button" className="btn small terciario" onClick={() => setDialogo("unificar")}>Unificar con otra</button>}
      {editando.activa ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={() => void aplicar("reactivar")}>Reactivar</button>
      )}
      {!estandar && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>}
    </>
  ) : undefined;

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Código" id="um_codigo" ancho={2} obligatorio>
            <input id="um_codigo" className="mono" maxLength={20} value={form.codigo} onChange={(e) => set("codigo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Nombre" id="um_nombre" ancho={2} obligatorio>
            <input id="um_nombre" maxLength={60} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="Plural" id="um_plural" ancho={2}>
            <input id="um_plural" maxLength={60} value={form.plural} onChange={(e) => set("plural", e.target.value)} />
          </Campo>
          {cambiaCodigo && total > 0 && (
            <p className="nota-campo nota-fila" role="note">Al guardar, {enArticulos} con «{editando.codigo}» {total === 1 ? "pasa" : "pasan"} a «{form.codigo.trim()}».</p>
          )}
          <Campo etiqueta="Otras formas de escribirla, separadas por comas" id="um_sinonimos" ancho={6}>
            <input id="um_sinonimos" maxLength={200} value={form.sinonimos} onChange={(e) => set("sinonimos", e.target.value)} />
          </Campo>
          <h3 className="seccion-ficha">Medida</h3>
          <Campo etiqueta="Qué mide" id="um_magnitud" ancho={2}>
            <select id="um_magnitud" value={form.magnitud} onChange={(e) => set("magnitud", e.target.value as MagnitudUnidad)}>
              {MAGNITUDES.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}
            </select>
          </Campo>
          {referencia && (
            <Campo etiqueta={`Equivale a (${referencia})`} id="um_equivalencia" ancho={2}>
              <input id="um_equivalencia" className="num" inputMode="decimal" value={form.equivalencia} onChange={(e) => set("equivalencia", e.target.value)} />
            </Campo>
          )}
          <Campo etiqueta="Decimales al pedir" id="um_decimales" ancho={1}>
            <select id="um_decimales" value={form.decimales} onChange={(e) => set("decimales", e.target.value)}>
              {["0", "1", "2", "3"].map((d) => <option key={d} value={d}>{d}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="Código EDI" id="um_edi" ancho={1}>
            <input id="um_edi" className="mono" maxLength={3} value={form.codigoEdi} onChange={(e) => set("codigoEdi", e.target.value.toUpperCase())} />
          </Campo>
          {form.magnitud === "Envase" && <p className="nota-campo nota-fila">Lo que contiene un envase se indica en cada artículo.</p>}
          {editando && <SeccionRegistro tercero={{ ...editando, activo: editando.activa }} prefijo="um" />}
        </div>
      ),
    },
    ...(editando
      ? [{
          id: "articulos",
          titulo: `Artículos${total ? ` (${total})` : ""}`,
          contenido: <PestanaArticulos uso={uso} error={errorUso} />,
        }]
      : []),
  ];

  return (
    <>
      <Ficha titulo={editando ? editando.nombre : "Nueva unidad de medida"} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar}
        acciones={acciones} soloLectura={!puedeEditar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {dialogo === "baja" && editando && (
        <Confirmacion titulo={`Dar de baja «${editando.codigo}»`} textoAceptar="Dar de baja" onAceptar={() => aplicar("baja")} onCancelar={() => setDialogo(null)}>
          Deja de ofrecerse al dar de alta o cambiar artículos.{total > 0 ? ` Los que ya la usan (${total}) la conservan.` : ""}
        </Confirmacion>
      )}
      {dialogo === "restablecer" && editando && (
        <Confirmacion titulo={`Restablecer «${editando.codigo}»`} textoAceptar="Restablecer" onAceptar={() => aplicar("restablecer")} onCancelar={() => setDialogo(null)}>
          Vuelve al código, el nombre, la medida y el código EDI de la lista estándar. Las otras formas de escribirla se conservan
          {total > 0 ? ` y ${enArticulos} ${total === 1 ? "toma" : "toman"} el código de la lista` : ""}.
        </Confirmacion>
      )}
      {dialogo === "unificar" && editando && (
        <Confirmacion titulo={`Unificar «${editando.codigo}» con otra`} textoAceptar="Unificar" onAceptar={unificar} onCancelar={() => setDialogo(null)}>
          <span className="campo">
            <label htmlFor="um_destino">Unidad que se queda</label>
            <select id="um_destino" value={destino} onChange={(e) => setDestino(e.target.value)}>
              <option value="">Elige unidad</option>
              {otras.map((u) => <option key={u.id} value={u.id}>{u.codigo} · {u.nombre}</option>)}
            </select>
          </span>
          {total > 0 ? `${enArticulos} ${total === 1 ? "pasa" : "pasan"} a ella. ` : ""}«{editando.codigo}» desaparece del maestro y queda como otra
          forma de escribirla.
        </Confirmacion>
      )}
      {dialogo === "eliminar" && editando && (
        total > 0 || familiasConElla.length > 0 ? (
          <Confirmacion titulo={`No se puede eliminar «${editando.codigo}»`} onCancelar={() => setDialogo(null)}>
            {total > 0 ? `La ${total === 1 ? "usa" : "usan"} ${enArticulos}` : `La toman los artículos nuevos de ${familiasConElla.join(", ")}`}. Unifícala con otra o dala de baja para que no se ofrezca.
          </Confirmacion>
        ) : (
          <Confirmacion titulo={`Eliminar «${editando.codigo}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
            Ningún artículo la usa. Se elimina del todo.
          </Confirmacion>
        )
      )}
    </>
  );
}

/** Artículos que usan la unidad: para qué y cuántas unidades base contiene en cada uno. */
function PestanaArticulos({ uso, error }: { uso: UsoUnidad | null; error: string }) {
  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!uso) return <p className="vacio-ficha">Cargando…</p>;
  const deFamilias = uso.familias?.length ? (
    <p className="nota-campo">La toman los artículos nuevos de {uso.familias.length === 1 ? "la familia" : "las familias"} {uso.familias.join(", ")}.</p>
  ) : null;
  if (uso.total === 0) return <><p className="vacio-ficha">Ningún artículo la usa.</p>{deFamilias}</>;
  return (
    <>
      <table className="tabla-ficha" aria-label="Artículos que usan la unidad">
        <thead>
          <tr><th>Código</th><th>Artículo</th><th>Uso</th><th className="num">Contiene</th></tr>
        </thead>
        <tbody>
          {uso.articulos.map((a) => (
            <tr key={a.id}>
              <td className="mono">{a.codigo ?? "—"}</td>
              <td>{a.nombre}</td>
              <td>{usoEnArticulo(a)}</td>
              <td className="num">{a.esBase ? "" : cantidadCon(a.factor, a.unidadBase)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {uso.total > uso.articulos.length && <p className="nota-campo">Se muestran los {uso.articulos.length} primeros de {uso.total}.</p>}
      {deFamilias}
    </>
  );
}
