import { useEffect, useId, useState, type ReactNode } from "react";
import { api } from "../lib/cliente";
import { ApiError } from "../lib/api";
import { fecha } from "../lib/format";
import { sesion } from "../lib/sesion";
import { Campo } from "./Ficha";

/** Ficha de un tercero que se puede dar de baja, reactivar o eliminar. */
export interface TerceroConBaja {
  id: string;
  nombre: string;
  nombreComercial?: string | null;
  activo: boolean;
  fechaBaja?: string | null;
  creadoEn?: string | null;
  actualizadoEn?: string | null;
}

interface Opciones<T extends TerceroConBaja> {
  /** Recurso de la API: «clientes», «proveedores», «comerciales», «transportistas», «agricultores» o «productos» (artículos). */
  recurso: "clientes" | "proveedores" | "comerciales" | "transportistas" | "agricultores" | "productos";
  /** Cómo se nombra en los textos: «el cliente», «el proveedor», «el acreedor». */
  articulo: string;
  /** La ficha abierta (null en un alta: no hay acciones). */
  tercero: T | null;
  /** Dado de baja o reactivado: la ficha sigue abierta con el estado nuevo (sin perder lo que se está editando). */
  onEstado: (tercero: T) => void;
  /** Eliminado: la ficha se cierra con este mensaje. */
  onEliminado: (mensaje: string) => void;
  /** La lista de detrás ha cambiado (sale o vuelve el tercero). */
  onCambio: () => void;
}

type Dialogo = { tipo: "baja" } | { tipo: "eliminar" } | { tipo: "en-uso"; mensaje: string } | { tipo: "error"; mensaje: string };

/** Permiso que exige la API para dar de baja, reactivar o eliminar (el mismo que para darlo de alta). */
const PERMISO: Record<Opciones<TerceroConBaja>["recurso"], string> = {
  clientes: "cliente.gestionar", proveedores: "gasto.gestionar", comerciales: "empresa.ajustes", transportistas: "empresa.ajustes",
  agricultores: "gasto.gestionar", productos: "producto.gestionar",
};

/** Qué documentos nuevos dejan de admitirlo al darlo de baja. */
const DOCUMENTOS: Record<Opciones<TerceroConBaja>["recurso"], string> = {
  clientes: "presupuestos, pedidos y facturas nuevos (lo ya pedido se puede seguir sirviendo y facturando)",
  proveedores: "pedidos de compra y facturas de gasto nuevos",
  comerciales: "presupuestos, pedidos ni facturas nuevos con él: los de sus clientes saldrán sin comercial hasta que les asignes otro",
  transportistas: "pedidos, albaranes, facturas ni cartas de porte nuevos con él (lo ya pedido con él se sigue sirviendo y facturando), ni se propondrá a sus clientes, proveedores y rutas",
  agricultores: "recibos de compensación ni liquidaciones nuevos; si se le compra con una ficha de proveedor, esa ficha sigue como está (dala de baja aparte si ya no se le compra)",
  productos: "presupuestos, pedidos, facturas ni tickets nuevos, ni en pedidos de compra (lo ya pedido se sigue sirviendo y facturando); conserva su stock",
};

/** Qué se borra al eliminarlo, además de la ficha. */
const ELIMINA: Record<Opciones<TerceroConBaja>["recurso"], string> = {
  clientes: "sus condiciones en todas las empresas del grupo",
  proveedores: "sus condiciones en todas las empresas del grupo",
  comerciales: "sus comisiones particulares",
  transportistas: "sus vehículos y conductores",
  agricultores: "sus datos de socio (su ficha de proveedor, si la tiene, no se toca)",
  productos: "su histórico de precios, su imagen, sus proveedores y su composición",
};

interface BajaRespuesta {
  id: string;
  eliminado: boolean;
  activo: boolean;
}

/**
 * Acciones de baja de la ficha de un cliente o proveedor: «Dar de baja» (o «Reactivar») y «Eliminar», en el pie de
 * la ficha con menos peso que Guardar. Eliminar solo borra lo que no se ha usado; si ya tiene documentos, la API lo
 * rechaza y aquí se ofrece darlo de baja, que conserva su histórico.
 */
export function useBajaTercero<T extends TerceroConBaja>({ recurso, articulo, tercero, onEstado, onEliminado, onCambio }: Opciones<T>) {
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [ocupado, setOcupado] = useState(false);

  // En un alta no hay nada que dar de baja; sin el permiso, la ficha no ofrece acciones que la API rechazaría.
  if (!tercero || !sesion.tienePermiso(PERMISO[recurso])) return { acciones: undefined, dialogo: null };
  const id = tercero.id;
  const nombre = tercero.nombreComercial || tercero.nombre;
  const sustantivo = articulo.replace(/^el /, "");
  const ruta = `/${recurso}/${id}`;
  // Un artículo es una cosa: «Dar de baja «Tomate»» y «No se podrá poner en…», no «a» ni «se le».
  const esCosa = recurso === "productos";

  async function cambiarEstado(activo: boolean) {
    await api.post<BajaRespuesta>(`${ruta}/${activo ? "reactivar" : "baja"}`);
    // La ficha guardada trae la fecha de baja y la de modificación; si no se puede leer, se marca a mano.
    const fresco = await api.get<T>(ruta).catch(() => null);
    onEstado(fresco?.id === id ? fresco : { ...(tercero as T), activo, fechaBaja: activo ? null : new Date().toISOString() });
    onCambio();
  }

  async function reactivar() {
    setOcupado(true);
    try {
      await cambiarEstado(true);
    } catch (e) {
      setDialogo({ tipo: "error", mensaje: e instanceof Error ? e.message : "No se pudo reactivar." });
    } finally {
      setOcupado(false);
    }
  }

  async function eliminar() {
    try {
      await api.del<BajaRespuesta>(ruta);
    } catch (e) {
      if (e instanceof ApiError && e.codigo?.endsWith(".en_uso")) {
        setDialogo({ tipo: "en-uso", mensaje: e.message });
        return;
      }
      throw e;
    }
    setDialogo(null);
    onEliminado(`${sustantivo.charAt(0).toUpperCase()}${sustantivo.slice(1)} eliminado.`);
  }

  async function darDeBaja() {
    await cambiarEstado(false);
    setDialogo(null);
  }

  const acciones = (
    <>
      {tercero.activo ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo({ tipo: "baja" })}>Dar de baja</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={reactivar} disabled={ocupado}>{ocupado ? "Reactivando…" : "Reactivar"}</button>
      )}
      <button type="button" className="btn small terciario peligro" onClick={() => setDialogo({ tipo: "eliminar" })}>Eliminar</button>
    </>
  );

  let contenido: ReactNode = null;
  if (dialogo?.tipo === "baja") {
    contenido = (
      <Confirmacion titulo={`Dar de baja ${esCosa ? "" : "a "}«${nombre}»`} textoAceptar="Dar de baja" onAceptar={darDeBaja} onCancelar={() => setDialogo(null)}>
        {esCosa ? "No se podrá poner en" : "No se le podrán hacer"} {DOCUMENTOS[recurso]}. Se conserva todo su histórico y puedes reactivarlo cuando quieras.
      </Confirmacion>
    );
  } else if (dialogo?.tipo === "eliminar") {
    contenido = (
      <Confirmacion titulo={`Eliminar «${nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
        Se borra la ficha y {ELIMINA[recurso]}. Solo es posible si {articulo} no se ha usado en ningún documento ni apunte.
      </Confirmacion>
    );
  } else if (dialogo?.tipo === "en-uso") {
    contenido = tercero.activo ? (
      <Confirmacion titulo={`No se puede eliminar «${nombre}»`} textoAceptar="Dar de baja" onAceptar={darDeBaja} onCancelar={() => setDialogo(null)}>
        {dialogo.mensaje}
      </Confirmacion>
    ) : (
      <Confirmacion titulo={`No se puede eliminar «${nombre}»`} onCancelar={() => setDialogo(null)}>
        {dialogo.mensaje.split(/ Puedes darl[oa] de baja/)[0]} Ya está dado de baja: {esCosa ? "no se pone en" : "no se le hacen"} documentos nuevos y se
        conserva su histórico.
      </Confirmacion>
    );
  } else if (dialogo?.tipo === "error") {
    contenido = (
      <Confirmacion titulo={`No se pudo reactivar «${nombre}»`} onCancelar={() => setDialogo(null)}>
        {dialogo.mensaje}
      </Confirmacion>
    );
  }

  return { acciones, dialogo: contenido };
}

interface ConfirmacionProps {
  titulo: string;
  children: ReactNode;
  /** Botón que confirma; sin él, el diálogo solo informa y se cierra con «Entendido». */
  textoAceptar?: string;
  /** La acción destruye datos: el botón va en rojo. */
  peligro?: boolean;
  onAceptar?: () => Promise<void> | void;
  onCancelar: () => void;
}

/** Diálogo de confirmación encima de una ficha abierta; Escape lo cierra sin cerrar la ficha. */
export function Confirmacion({ titulo, children, textoAceptar, peligro, onAceptar, onCancelar }: ConfirmacionProps) {
  const [haciendo, setHaciendo] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const idTitulo = useId();

  useEffect(() => {
    function alPulsar(e: KeyboardEvent) {
      if (e.key !== "Escape") return;
      e.stopImmediatePropagation();
      onCancelar();
    }
    // En captura: antes que el Escape de la ficha, que la cerraría entera.
    window.addEventListener("keydown", alPulsar, true);
    return () => window.removeEventListener("keydown", alPulsar, true);
  }, [onCancelar]);

  async function aceptar() {
    if (!onAceptar) return;
    setHaciendo(true);
    setError(null);
    try {
      await onAceptar();
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo completar.");
    } finally {
      setHaciendo(false);
    }
  }

  return (
    <div className="ficha-fondo confirmacion-fondo">
      <div className="ficha ficha-aviso" role="alertdialog" aria-modal="true" aria-labelledby={idTitulo}>
        <h2 id={idTitulo} className="titulo-aviso">{titulo}</h2>
        <p>{children}</p>
        <div className="ficha-pie">
          {error && <span className="ficha-error" role="alert">{error}</span>}
          {onAceptar && textoAceptar ? (
            <>
              <button type="button" className="btn small secondary" onClick={onCancelar}>Cancelar</button>
              <button type="button" className={`btn small${peligro ? " danger" : ""}`} onClick={aceptar} disabled={haciendo} autoFocus>
                {haciendo ? `${textoAceptar}…` : textoAceptar}
              </button>
            </>
          ) : (
            <button type="button" className="btn small" onClick={onCancelar} autoFocus>Entendido</button>
          )}
        </div>
      </div>
    </div>
  );
}

/** Fechas de la ficha (alta, última modificación y, si lo está, baja): datos de solo lectura al pie de Notas. */
export function SeccionRegistro({ tercero, prefijo }: { tercero: TerceroConBaja; prefijo: string }) {
  const campos = [
    { id: "alta", etiqueta: "Fecha de alta", valor: tercero.creadoEn },
    { id: "modificacion", etiqueta: "Última modificación", valor: tercero.actualizadoEn },
    ...(tercero.activo ? [] : [{ id: "baja", etiqueta: "Fecha de baja", valor: tercero.fechaBaja }]),
  ].filter((c) => c.valor);
  if (campos.length === 0) return null;
  return (
    <>
      <h3 className="seccion-ficha">Registro</h3>
      {campos.map((c) => (
        <Campo key={c.id} etiqueta={c.etiqueta} id={`${prefijo}_${c.id}`}>
          <input id={`${prefijo}_${c.id}`} value={fecha(c.valor)} readOnly />
        </Campo>
      ))}
    </>
  );
}
