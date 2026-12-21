import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import {
  cuerpoEntidad, describirUso, formatoCodigo, formularioEntidadDe, formularioEntidadVacio, LONGITUD_CODIGO, LONGITUD_EMAIL, LONGITUD_NOMBRE,
  LONGITUD_NOTAS, LONGITUD_TELEFONO, LONGITUD_WEB, nombrePais, nombreRol, PAISES_BANCARIOS, paisBancario,
  type EntidadBancaria, type FormularioEntidad, type UsoEntidadBancaria,
} from "../lib/entidadesBancarias";

interface Props {
  /** La entidad a editar; null para darla de alta. */
  entidad: EntidadBancaria | null;
  onCerrar: () => void;
  /** Guardada o eliminada: la ficha se cierra; la entidad como quedó y el mensaje para el usuario. */
  onGuardado: (entidad: EntidadBancaria | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (activar, dar de baja, restablecer): hay que refrescar la lista. */
  onCambio: () => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

const OTRO_PAIS = "__otro";

/**
 * Ficha de una entidad bancaria: país y código en el IBAN, nombre y BIC que se proponen en las cuentas, contacto de la
 * entidad y las cuentas de terceros y de la empresa que están en ella. Las de la lista estándar no cambian de país ni
 * de código; si se les cambia el nombre o el BIC, se pueden restablecer.
 */
export function FichaEntidadBancaria({ entidad, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [editando, setEditando] = useState<EntidadBancaria | null>(entidad);
  const [form, setForm] = useState<FormularioEntidad>(() => (entidad ? formularioEntidadDe(entidad) : formularioEntidadVacio()));
  const [otroPais, setOtroPais] = useState(() => !!entidad && !paisBancario(entidad.pais));
  const [uso, setUso] = useState<UsoEntidadBancaria | null>(null);
  const [errorUso, setErrorUso] = useState("");
  const [dialogo, setDialogo] = useState<"eliminar" | "baja" | "restablecer" | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const puedeEditar = sesion.tienePermiso("empresa.ajustes");

  const cargarUso = useCallback(() => {
    if (!editando) return;
    api.get<UsoEntidadBancaria>(`/entidades-bancarias/${editando.id}/uso`)
      .then((u) => setUso(u ?? { terceros: [], propias: [] }))
      .catch((e: Error) => setErrorUso(e.message));
  }, [editando]);
  useEffect(cargarUso, [cargarUso]);

  const set = <K extends keyof FormularioEntidad>(campo: K, valor: FormularioEntidad[K]) => setForm((f) => ({ ...f, [campo]: valor }));

  async function guardar() {
    let datos: ReturnType<typeof cuerpoEntidad>;
    try {
      datos = cuerpoEntidad(form);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "Revisa los datos.", "datos");
    }
    try {
      const guardada = editando
        ? await api.put<EntidadBancaria>(`/entidades-bancarias/${editando.id}`, datos)
        : await api.post<EntidadBancaria>("/entidades-bancarias", datos);
      onGuardado(guardada ?? editando ?? undefined, editando ? "Entidad guardada." : "Entidad dada de alta.");
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  /** Da de alta o de baja la entidad tal como está guardada (sin los cambios sin guardar del formulario). */
  async function cambiarEstado(activa: boolean) {
    if (!editando) return;
    setOcupado(true);
    try {
      const actualizada = await api.put<EntidadBancaria>(`/entidades-bancarias/${editando.id}`, { activa });
      if (actualizada) setEditando(actualizada);
      setForm((f) => ({ ...f, activa }));
      setDialogo(null);
      onCambio();
    } finally {
      setOcupado(false);
    }
  }

  async function restablecer() {
    if (!editando) return;
    const actualizada = await api.post<EntidadBancaria>(`/entidades-bancarias/${editando.id}/restablecer`, {});
    if (actualizada) {
      setEditando(actualizada);
      setForm((f) => ({ ...f, nombre: actualizada.nombre, bic: actualizada.bic ?? "" }));
    }
    setDialogo(null);
    onCambio();
  }

  async function eliminar() {
    if (!editando) return;
    await api.del(`/entidades-bancarias/${editando.id}`);
    setDialogo(null);
    onGuardado(undefined, `Entidad «${editando.nombre}» eliminada.`);
  }

  const totalUso = uso ? uso.terceros.length + uso.propias.length : editando?.cuentas ?? 0;
  const textoUso = uso ? describirUso(uso.terceros.length, uso.propias.length) : describirUso(editando?.cuentas ?? 0, 0);
  const estandar = !!editando?.estandar;
  const formato = formatoCodigo(form.pais);

  const titulo = editando ? editando.nombre : "Nueva entidad bancaria";
  const subtitulo = editando ? (
    <>
      <span>{editando.paisNombre}</span>
      {editando.codigo && <span>· <span className="mono">{editando.codigo}</span></span>}
      {editando.bic && <span>· <span className="mono">{editando.bic}</span></span>}
      <span>· {estandar ? "Lista estándar" : "Del grupo"}</span>
      {editando.cambiadaRespectoDeLaLista && <span className="pill warn">Cambiada respecto de la lista</span>}
      {!editando.activa && <span className="pill err">De baja</span>}
    </>
  ) : undefined;

  const acciones = editando && puedeEditar ? (
    <>
      {editando.cambiadaRespectoDeLaLista && (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("restablecer")}>Restablecer</button>
      )}
      {editando.activa ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={() => void cambiarEstado(true)} disabled={ocupado}>
          {ocupado ? "Dando de alta…" : "Dar de alta"}
        </button>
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
          <Campo etiqueta="País" id="eb_pais" ancho={2}>
            <select id="eb_pais" value={otroPais ? OTRO_PAIS : form.pais} disabled={estandar}
              onChange={(e) => {
                const v = e.target.value;
                setOtroPais(v === OTRO_PAIS);
                set("pais", v === OTRO_PAIS ? "" : v);
              }}>
              {PAISES_BANCARIOS.map((p) => <option key={p.codigo} value={p.codigo}>{p.nombre}</option>)}
              <option value={OTRO_PAIS}>Otro país</option>
            </select>
          </Campo>
          {otroPais && (
            <Campo etiqueta="Código de país (ISO)" id="eb_pais_iso" ancho={1}>
              <input id="eb_pais_iso" className="mono" maxLength={2} value={form.pais} disabled={estandar}
                onChange={(e) => set("pais", e.target.value.toUpperCase())} />
            </Campo>
          )}
          <Campo etiqueta={formato ? `Código de entidad (${formato})` : "Código de entidad"} id="eb_codigo" ancho={otroPais ? 3 : 4} obligatorio={!!formato}>
            <input id="eb_codigo" className="mono" maxLength={LONGITUD_CODIGO} value={form.codigo} disabled={estandar}
              onChange={(e) => set("codigo", e.target.value.toUpperCase())} />
          </Campo>
          <Campo etiqueta="Nombre" id="eb_nombre" ancho={4} obligatorio>
            <input id="eb_nombre" maxLength={LONGITUD_NOMBRE} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="BIC (SWIFT)" id="eb_bic" ancho={2}>
            <input id="eb_bic" className="mono" maxLength={11} value={form.bic} onChange={(e) => set("bic", e.target.value.toUpperCase())} />
          </Campo>
          {estandar && editando && (
            <div className="campo ancho-6">
              <p className="nota-fila" role="note">
                En la lista estándar: <strong>{editando.nombreEstandar ?? editando.nombre}</strong>
                {editando.bicEstandar ? <> · <span className="mono">{editando.bicEstandar}</span></> : null}.
                El país y el código no cambian; el nombre y el BIC se pueden ajustar y restablecer.
              </p>
            </div>
          )}
          <Campo etiqueta="Notas" id="eb_notas" ancho={6}>
            <textarea id="eb_notas" rows={3} maxLength={LONGITUD_NOTAS} value={form.notas} onChange={(e) => set("notas", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={{ ...editando, activo: editando.activa }} prefijo="eb" />}
        </div>
      ),
    },
    {
      id: "contacto",
      titulo: "Contacto",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Teléfono" id="eb_telefono" ancho={2}>
            <input id="eb_telefono" type="tel" maxLength={LONGITUD_TELEFONO} value={form.telefono} onChange={(e) => set("telefono", e.target.value)} />
          </Campo>
          <Campo etiqueta="Email" id="eb_email" ancho={4}>
            <input id="eb_email" type="email" maxLength={LONGITUD_EMAIL} value={form.email} onChange={(e) => set("email", e.target.value)} />
          </Campo>
          <Campo etiqueta="Web" id="eb_web" ancho={6}>
            <input id="eb_web" maxLength={LONGITUD_WEB} value={form.web} onChange={(e) => set("web", e.target.value)} />
          </Campo>
        </div>
      ),
    },
    ...(editando
      ? [{
          id: "cuentas",
          titulo: `Cuentas${totalUso ? ` (${totalUso})` : ""}`,
          contenido: <PestanaCuentas uso={uso} error={errorUso} />,
        }]
      : []),
  ];

  return (
    <>
      <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={acciones}
        soloLectura={!puedeEditar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {dialogo === "baja" && editando && (
        <Confirmacion titulo={`Dar de baja «${editando.nombre}»`} textoAceptar="Dar de baja" onAceptar={() => cambiarEstado(false)} onCancelar={() => setDialogo(null)}>
          Deja de proponerse al teclear un IBAN de {nombrePais(editando.pais)} con el código {editando.codigo ?? "—"}: las cuentas nuevas
          quedan sin entidad ni BIC hasta que se escriban a mano.
          {textoUso ? ` Las que ya hay (${textoUso}) conservan lo que tienen guardado.` : ""}
        </Confirmacion>
      )}
      {dialogo === "restablecer" && editando && (
        <Confirmacion titulo={`Restablecer «${editando.nombre}»`} textoAceptar="Restablecer" onAceptar={restablecer} onCancelar={() => setDialogo(null)}>
          Vuelve al nombre «{editando.nombreEstandar}»{editando.bicEstandar ? ` y al BIC ${editando.bicEstandar}` : ""} de la lista estándar.
          El contacto y las notas no cambian.
        </Confirmacion>
      )}
      {dialogo === "eliminar" && editando && (
        totalUso > 0 ? (
          <Confirmacion titulo={`No se puede eliminar «${editando.nombre}»`} onCancelar={() => setDialogo(null)}>
            Tiene {textoUso}. Dala de baja para que no se proponga en cuentas nuevas.
          </Confirmacion>
        ) : (
          <Confirmacion titulo={`Eliminar «${editando.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
            Ninguna cuenta de terceros ni de la empresa está en esta entidad. Se elimina del todo.
          </Confirmacion>
        )
      )}
    </>
  );
}

/** Cuentas de terceros (con las fichas de su titular) y de la empresa que están en la entidad. */
function PestanaCuentas({ uso, error }: { uso: UsoEntidadBancaria | null; error: string }) {
  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!uso) return <p className="muted">Cargando…</p>;
  if (uso.terceros.length === 0 && uso.propias.length === 0) {
    return <p className="vacio-ficha">Ninguna cuenta de terceros ni de la empresa está en esta entidad.</p>;
  }
  return (
    <>
      {uso.terceros.length > 0 && (
        <>
          <h3 className="seccion-ficha">Cuentas de terceros</h3>
          <table className="tabla-ficha" aria-label="Cuentas de terceros">
            <thead>
              <tr><th>Titular</th><th>NIF</th><th>Fichas</th><th>IBAN</th><th>Uso</th><th>Estado</th></tr>
            </thead>
            <tbody>
              {uso.terceros.map((c) => (
                <tr key={c.cuentaId}>
                  <td>{c.sujeto}{c.titular && c.titular !== c.sujeto ? <span className="muted"> · {c.titular}</span> : null}</td>
                  <td className="mono">{c.nif ?? "—"}</td>
                  <td>{c.fichas.length ? c.fichas.map((f) => `${nombreRol(f.rol)}${f.codigo ? ` ${f.codigo}` : ""}`).join(", ") : "—"}</td>
                  <td className="mono">{c.iban}</td>
                  <td>{[c.predeterminadaCobros ? "Cobros" : "", c.predeterminadaPagos ? "Pagos" : ""].filter(Boolean).join(" y ") || "—"}</td>
                  <td>{c.activa ? "Activa" : <span className="pill err">De baja</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {uso.propias.length > 0 && (
        <>
          <h3 className="seccion-ficha">Cuentas de la empresa</h3>
          <table className="tabla-ficha" aria-label="Cuentas de la empresa">
            <thead>
              <tr><th>Alias</th><th>IBAN</th><th>Banco</th><th>Estado</th></tr>
            </thead>
            <tbody>
              {uso.propias.map((c) => (
                <tr key={c.id}>
                  <td>{c.alias}</td>
                  <td className="mono">{c.iban}</td>
                  <td>{c.banco ?? "—"}</td>
                  <td>{c.activa ? "Activa" : <span className="pill err">De baja</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </>
  );
}
