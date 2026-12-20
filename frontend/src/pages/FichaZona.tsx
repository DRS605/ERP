import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { Confirmacion } from "../components/BajaTercero";
import { cuerpoZona, DIAS_SEMANA, formularioZonaDe, formularioZonaVacio, proximoTexto, type ClienteDeZona, type FormularioZona, type Zona } from "../lib/zonas";
import type { Opcion } from "../lib/tipos";

interface Props {
  /** La zona a editar; null para darla de alta. */
  zona: Zona | null;
  onCerrar: () => void;
  /** Guardada o eliminada: la ficha se cierra; la zona como quedó y el mensaje para el usuario. */
  onGuardado: (zona: Zona | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (activar o desactivar): hay que refrescar la lista. */
  onCambio: () => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

/** Pestaña en la que se corrige un error del servidor. */
const pestanaZona = (mensaje: string) => (mensaje.toLowerCase().includes("instrucciones") ? "instrucciones" : "datos");

/**
 * Ficha de una zona o ruta de reparto: nombre y código, días en que sale la ruta, transportista que la cubre,
 * orden, instrucciones de reparto y los clientes que van en ella (por su ficha o por una dirección de envío).
 */
export function FichaZona({ zona, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [editando, setEditando] = useState<Zona | null>(zona);
  const [form, setForm] = useState<FormularioZona>(() => (zona ? formularioZonaDe(zona) : formularioZonaVacio()));
  const [transportistas, setTransportistas] = useState<Opcion[]>([]);
  const [dialogo, setDialogo] = useState<"eliminar" | "desactivar" | null>(null);
  const [ocupado, setOcupado] = useState(false);

  useEffect(() => {
    api.get<Opcion[]>("/transportistas").then((l) => setTransportistas(l ?? [])).catch(() => setTransportistas([]));
  }, []);

  const set = <K extends keyof FormularioZona>(campo: K, valor: FormularioZona[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const alternarDia = (d: number) => setForm((f) => ({ ...f, dias: f.dias.includes(d) ? f.dias.filter((x) => x !== d) : [...f.dias, d] }));

  async function guardar() {
    let datos: ReturnType<typeof cuerpoZona>;
    try {
      datos = cuerpoZona(form);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "Revisa los datos.", "datos");
    }
    try {
      const guardada = editando ? await api.put<Zona>(`/zonas-reparto/${editando.id}`, datos) : await api.post<Zona>("/zonas-reparto", datos);
      onGuardado(guardada ?? editando ?? undefined, editando ? "Zona guardada." : "Zona dada de alta.");
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, pestanaZona(mensaje));
    }
  }

  /** Activa o desactiva la zona tal como está guardada (sin los cambios sin guardar del formulario). */
  async function cambiarEstado(activa: boolean) {
    if (!editando) return;
    setOcupado(true);
    try {
      const actualizada = await api.put<Zona>(`/zonas-reparto/${editando.id}`, { ...cuerpoZona(formularioZonaDe(editando)), activa });
      if (actualizada) setEditando(actualizada);
      setForm((f) => ({ ...f, activa }));
      setDialogo(null);
      onCambio();
    } finally {
      setOcupado(false);
    }
  }

  async function eliminar() {
    if (!editando) return;
    await api.del(`/zonas-reparto/${editando.id}`);
    setDialogo(null);
    onGuardado(undefined, `Zona «${editando.nombre}» eliminada.`);
  }

  const enUso = !!editando && editando.clientes + editando.direcciones > 0;
  const usoTexto = editando ? describirUso(editando) : "";

  const titulo = editando ? editando.nombre : "Nueva zona de reparto";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span>Ruta <span className="mono">{editando.codigo}</span></span>}
      {editando.diasTexto && <span>· Sale {editando.diasTexto}</span>}
      {editando.proximoReparto && editando.activa && <span>· Próximo reparto el {proximoTexto(editando.proximoReparto)}</span>}
      {!editando.activa && <span className="pill err">Desactivada</span>}
    </>
  ) : undefined;

  const acciones = editando ? (
    <>
      {editando.activa ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("desactivar")}>Desactivar</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={() => void cambiarEstado(true)} disabled={ocupado}>
          {ocupado ? "Activando…" : "Activar"}
        </button>
      )}
      <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>
    </>
  ) : undefined;

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Código" id="zr_codigo" ancho={1}>
            <input id="zr_codigo" className="mono" maxLength={20} value={form.codigo} onChange={(e) => set("codigo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Nombre de la zona o ruta" id="zr_nombre" ancho={4}>
            <input id="zr_nombre" maxLength={100} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="Orden" id="zr_orden" ancho={1}>
            <input id="zr_orden" inputMode="numeric" className="num" value={form.orden} onChange={(e) => set("orden", e.target.value)} />
          </Campo>
          <div className="campo ancho-3">
            <label id="zr_dias">Días de reparto</label>
            <div className="segmentado dias-reparto" role="group" aria-labelledby="zr_dias">
              {DIAS_SEMANA.map((d) => (
                <button key={d.dia} type="button" title={d.nombre} aria-label={d.nombre} aria-pressed={form.dias.includes(d.dia)}
                  className={form.dias.includes(d.dia) ? "activo" : ""} onClick={() => alternarDia(d.dia)}>
                  {d.corto}
                </button>
              ))}
            </div>
          </div>
          <Campo etiqueta="Transportista de la ruta" id="zr_transp" ancho={3}>
            <SelectorMaestro id="zr_transp" valor={form.transportistaId} opciones={transportistas} onCambio={(v) => set("transportistaId", v)}
              vacioTexto="Sin transportista fijo" />
          </Campo>
          <div className="campo ancho-6">
            <p className="nota-campo">
              Los pedidos, albaranes y facturas de los clientes de esta zona que no tienen un transportista habitual llevan el de la ruta.
            </p>
          </div>
        </div>
      ),
    },
    {
      id: "instrucciones",
      titulo: "Instrucciones",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Instrucciones de reparto" id="zr_obs" ancho={6}>
            <textarea id="zr_obs" rows={5} maxLength={1000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
        </div>
      ),
    },
    ...(editando
      ? [{
          id: "clientes",
          titulo: `Clientes${enUso ? ` (${editando.clientes + editando.direcciones})` : ""}`,
          contenido: <PestanaClientesZona zona={editando} />,
        }]
      : []),
  ];

  return (
    <>
      <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={acciones}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {dialogo === "desactivar" && editando && (
        <Confirmacion titulo={`Desactivar «${editando.nombre}»`} textoAceptar="Desactivar" onAceptar={() => cambiarEstado(false)} onCancelar={() => setDialogo(null)}>
          Deja de ofrecerse al asignar zona a un cliente o a una dirección de envío
          {enUso ? `; ${usoTexto} la conservan` : ""}. Tampoco propone su transportista en los documentos nuevos.
        </Confirmacion>
      )}
      {dialogo === "eliminar" && editando && (
        enUso ? (
          <Confirmacion titulo={`No se puede eliminar «${editando.nombre}»`} onCancelar={() => setDialogo(null)}>
            Está en uso: {usoTexto}. Desactívala para que no se asigne a nadie más; lo ya asignado se conserva.
          </Confirmacion>
        ) : (
          <Confirmacion titulo={`Eliminar «${editando.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
            Ningún cliente ni dirección de envío está en esta zona. Se elimina del todo.
          </Confirmacion>
        )
      )}
    </>
  );
}

/** «2 clientes por su ficha y 1 dirección de envío». */
function describirUso(z: Zona) {
  const partes: string[] = [];
  if (z.clientes) partes.push(z.clientes === 1 ? "1 cliente por su ficha" : `${z.clientes} clientes por su ficha`);
  if (z.direcciones) partes.push(z.direcciones === 1 ? "1 dirección de envío" : `${z.direcciones} direcciones de envío`);
  return partes.join(" y ");
}

/** Clientes de la zona: los que la tienen en su ficha y las direcciones de envío que están en ella. */
function PestanaClientesZona({ zona }: { zona: Zona }) {
  const [lista, setLista] = useState<ClienteDeZona[] | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let vivo = true;
    api
      .get<ClienteDeZona[]>(`/zonas-reparto/${zona.id}/clientes`)
      .then((l) => vivo && setLista(l ?? []))
      .catch((e: Error) => vivo && setError(e.message));
    return () => {
      vivo = false;
    };
  }, [zona.id]);

  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!lista) return <p className="muted">Cargando…</p>;
  if (lista.length === 0) {
    return (
      <p className="vacio-ficha">
        Ningún cliente va en esta zona. Se asigna en la ficha del cliente (pestaña Comercial) o en cada una de sus direcciones de envío.
      </p>
    );
  }
  return (
    <table className="tabla-ficha" aria-label="Clientes de la zona">
      <thead>
        <tr>
          <th>Código</th>
          <th>Cliente</th>
          <th>Por</th>
          <th>Dirección</th>
          <th>Recibe</th>
          <th>Horario y entrega</th>
        </tr>
      </thead>
      <tbody>
        {lista.map((c) => (
          <tr key={`${c.clienteId}-${c.direccionId ?? "ficha"}`}>
            <td className="mono">{c.codigo ?? "—"}</td>
            <td>
              {c.nombre}
              {!c.activo && <span className="pill err marca-baja">De baja</span>}
            </td>
            <td>{c.porFicha ? "Su ficha" : c.direccionNombre ? `Envío «${c.direccionNombre}»` : "Dirección de envío"}</td>
            <td>{[c.direccion, c.poblacion].filter(Boolean).join(", ") || "—"}</td>
            <td>{[c.contacto, c.telefono].filter(Boolean).join(" · ") || "—"}</td>
            <td>{c.observaciones ?? "—"}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
