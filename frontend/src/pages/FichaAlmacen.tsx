import { useCallback, useEffect, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { SelectorCentroCoste } from "../components/CentroCoste";
import { ContenidoDeAlmacen } from "../components/ContenidoDeAlmacen";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { SelectorPais } from "../components/IdentidadFiscal";
import { UbicacionesDeAlmacen } from "../components/UbicacionesDeAlmacen";
import {
  cuerpoAlmacen, formularioAlmacenDe, formularioAlmacenVacio, nombreTipoAlmacen, pestanaDeAlmacen, TIPOS_ALMACEN,
  type AlmacenCompleto, type FormularioAlmacen, type TipoAlmacen,
} from "../lib/almacenes";
import { ApiError } from "../lib/api";
import { useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { nombreUbicacion, ubicacionesDeEntrada, type Ubicacion } from "../lib/movimientosStock";
import { provinciaAlCambiarCp } from "../lib/provincias";
import { sesion } from "../lib/sesion";
import type { Opcion } from "../lib/tipos";

interface Props {
  /** El almacén que se edita; null para darlo de alta. */
  almacen: AlmacenCompleto | null;
  /** Es el primero de la empresa: será el principal. */
  primero?: boolean;
  onCerrar: () => void;
  /** Guardado o eliminado. Con un almacén, acaba de darse de alta. */
  onGuardado: (nuevo: AlmacenCompleto | undefined, mensaje: string) => void;
  /** Algo ha cambiado aunque la ficha siga abierta: la lista se refresca. */
  onCambio: () => void;
  pestana?: string;
}

type Dialogo = "bloquear" | "baja" | "eliminar" | "compartir" | { mensaje: string };

/** Ficha de un almacén: datos y tipo, dirección y contacto, sus ubicaciones con lo que hay en cada una, sus existencias y cómo se usa. */
export function FichaAlmacen({ almacen, primero, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [actual, setActual] = useState(almacen);
  const [form, setForm] = useState<FormularioAlmacen>(() => (almacen ? formularioAlmacenDe(almacen) : formularioAlmacenVacio()));
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [proveedores, setProveedores] = useState<Opcion[]>([]);
  const [ubicaciones, setUbicaciones] = useState<Ubicacion[]>([]);
  const centros = useCentrosCoste();
  const puede = sesion.tienePermiso("inventario.gestionar");
  const id = actual?.id;

  const leerUbicaciones = useCallback(() => {
    if (id) api.get<Ubicacion[]>(`/inventario/ubicaciones?almacenId=${id}`).then((l) => setUbicaciones(Array.isArray(l) ? l : [])).catch(() => setUbicaciones([]));
  }, [id]);
  useEffect(leerUbicaciones, [leerUbicaciones]);
  const conProveedor = form.tipo === "Deposito" && form.deposito === "proveedor";
  useEffect(() => {
    if (conProveedor) api.get<Opcion[]>("/proveedores").then((l) => setProveedores(Array.isArray(l) ? l : [])).catch(() => setProveedores([]));
  }, [conProveedor]);

  const poner = <K extends keyof FormularioAlmacen>(campo: K, valor: FormularioAlmacen[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const escribir = (campo: "codigo" | "nombre" | "matricula" | "responsable" | "telefono" | "email" | "horario" | "cuentaExistencias" | "observaciones") => (e: { target: { value: string } }) => poner(campo, e.target.value);
  const direccion = (cambio: Partial<FormularioAlmacen["direccion"]>) => setForm((f) => {
    const nueva = { ...f.direccion, ...cambio };
    if (cambio.codigoPostal !== undefined) nueva.provincia = provinciaAlCambiarCp(cambio.codigoPostal, f.direccion.codigoPostal, f.direccion.provincia, nueva.pais);
    return { ...f, direccion: nueva };
  });

  async function guardar() {
    let cuerpo: ReturnType<typeof cuerpoAlmacen>;
    try {
      cuerpo = cuerpoAlmacen(form);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "Revisa los datos.", "datos");
    }
    try {
      if (id) {
        await api.put<AlmacenCompleto>(`/inventario/almacenes/${id}`, cuerpo);
        onGuardado(undefined, "Almacén guardado.");
      } else {
        const creado = await api.post<AlmacenCompleto>("/inventario/almacenes", { ...cuerpo, esCompartido: form.esCompartido });
        onGuardado(creado ?? undefined, "Almacén dado de alta.");
      }
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", pestanaDeAlmacen(e instanceof ApiError ? e.codigo ?? undefined : undefined));
    }
  }

  /** Cambia el estado de la ficha guardada, sin tocar lo que se esté escribiendo. */
  async function hacer(peticion: () => Promise<AlmacenCompleto>) {
    const queda = await peticion();
    if (queda) setActual(queda);
    setDialogo(null);
    onCambio();
  }
  const ya = (peticion: () => Promise<AlmacenCompleto>) => hacer(peticion).catch((e: Error) => setDialogo({ mensaje: e.message }));
  const ruta = `/inventario/almacenes/${id}`;

  async function eliminar() {
    await api.del(ruta);
    setDialogo(null);
    onGuardado(undefined, `Almacén «${actual?.nombre}» eliminado.`);
  }

  const subtitulo = actual && (
    <>
      <span className="mono">{actual.codigo}</span>
      <span>· {nombreTipoAlmacen(actual.tipo)}{actual.depositario && ` en ${actual.depositario}`}</span>
      {actual.esCompartido && <span>· {actual.esPropio ? "Compartido con el grupo" : "De otra empresa del grupo"}</span>}
      {actual.esPrincipal && <span className="pill ok">Principal</span>}
      {actual.bloqueado && <span className="pill err">Bloqueado{actual.bloqueadoDesde && ` desde el ${fecha(actual.bloqueadoDesde)}`}</span>}
      {!actual.activo && <span className="pill">De baja</span>}
    </>
  );

  const acciones = actual && puede && (
    <>
      {actual.activo && !actual.esPrincipal && !actual.bloqueado && actual.tipo !== "Transito" && (
        <button type="button" className="btn small terciario" onClick={() => void ya(() => api.put(`${ruta}/principal`))}>Hacer principal</button>
      )}
      {actual.activo && (actual.bloqueado
        ? <button type="button" className="btn small terciario" onClick={() => void ya(() => api.post(`${ruta}/desbloquear`))}>Desbloquear</button>
        : <button type="button" className="btn small terciario" onClick={() => setDialogo("bloquear")}>Bloquear</button>)}
      {actual.esPropio && (actual.activo
        ? <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>
        : <button type="button" className="btn small terciario" onClick={() => void ya(() => api.post(`${ruta}/reactivar`))}>Reactivar</button>)}
      {actual.esPropio && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>}
    </>
  );

  const tipo = TIPOS_ALMACEN.find((t) => t.valor === form.tipo);
  const deposito = form.tipo === "Deposito";
  const pestanas = [
    {
      id: "datos", titulo: "Datos",
      contenido: (
        <div className="rejilla">
          {actual?.bloqueado && <p className="aviso error campo ancho-6" role="note">Bloqueado: {actual.motivoBloqueo}. No entra nada, y lo que hay ni se sirve ni se reserva. A mano se puede sacar, traspasar y contar.</p>}
          <Campo etiqueta="Código" id="al_codigo" ancho={1}><input id="al_codigo" className="mono" maxLength={20} value={form.codigo} onChange={escribir("codigo")} /></Campo>
          <Campo etiqueta="Nombre" id="al_nombre" ancho={3}><input id="al_nombre" maxLength={120} value={form.nombre} onChange={escribir("nombre")} /></Campo>
          <Campo etiqueta="Tipo" id="al_tipo">
            <select id="al_tipo" value={form.tipo} onChange={(e) => poner("tipo", e.target.value as TipoAlmacen)}>
              {TIPOS_ALMACEN.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}
            </select>
          </Campo>
          {tipo?.ayuda && <div className="campo ancho-6"><p className="nota-campo">{tipo.ayuda}</p></div>}
          {deposito && (
            <>
              <Campo etiqueta="Quién la tiene" id="al_dep">
                <select id="al_dep" value={form.deposito} onChange={(e) => setForm((f) => ({ ...f, deposito: e.target.value as FormularioAlmacen["deposito"], depositarioId: "", depositario: "" }))}>
                  <option value="cliente">Un cliente</option>
                  <option value="proveedor">Un proveedor</option>
                </select>
              </Campo>
              <Campo etiqueta={form.deposito === "cliente" ? "Cliente" : "Proveedor"} id="al_quien" ancho={4}>
                {form.deposito === "proveedor" ? (
                  <SelectorMaestro id="al_quien" valor={form.depositarioId} opciones={proveedores} onCambio={(v) => poner("depositarioId", v)} vacioTexto="Elige el proveedor" />
                ) : form.depositarioId ? (
                  <div className="elegido" id="al_quien">
                    <strong>{form.depositario || "Cliente"}</strong>
                    <button type="button" className="enlace" onClick={() => setForm((f) => ({ ...f, depositarioId: "", depositario: "" }))}>Cambiar</button>
                  </div>
                ) : (
                  <BuscadorCliente id="al_quien" onElegir={(c) => setForm((f) => ({ ...f, depositarioId: c.id, depositario: c.nombre }))} />
                )}
              </Campo>
            </>
          )}
          {form.tipo === "Movil" && <Campo etiqueta="Matrícula" id="al_mat"><input id="al_mat" className="mono" maxLength={15} value={form.matricula} onChange={escribir("matricula")} /></Campo>}
          <Campo etiqueta="Observaciones" id="al_obs" ancho={6}><textarea id="al_obs" rows={3} maxLength={1000} value={form.observaciones} onChange={escribir("observaciones")} /></Campo>
          {!actual && primero && <div className="campo ancho-6"><p className="nota-campo">Es el primero: será el principal, adonde va y de donde sale lo que no dice almacén.</p></div>}
        </div>
      ),
    },
    {
      id: "contacto", titulo: "Dirección y contacto",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Calle y número" id="al_calle" ancho={4}><input id="al_calle" maxLength={200} value={form.direccion.calle} onChange={(e) => direccion({ calle: e.target.value })} /></Campo>
          <Campo etiqueta="Código postal" id="al_cp"><input id="al_cp" inputMode="numeric" maxLength={10} value={form.direccion.codigoPostal} onChange={(e) => direccion({ codigoPostal: e.target.value })} /></Campo>
          <Campo etiqueta="Población" id="al_pob"><input id="al_pob" maxLength={120} value={form.direccion.poblacion} onChange={(e) => direccion({ poblacion: e.target.value })} /></Campo>
          <Campo etiqueta="Provincia" id="al_prov"><input id="al_prov" maxLength={120} value={form.direccion.provincia} onChange={(e) => direccion({ provincia: e.target.value })} /></Campo>
          <Campo etiqueta="País" id="al_pais"><SelectorPais id="al_pais" valor={form.direccion.pais} onCambio={(v) => direccion({ pais: v })} /></Campo>
          <h3 className="seccion-ficha">Contacto</h3>
          <Campo etiqueta="Responsable" id="al_resp"><input id="al_resp" maxLength={120} value={form.responsable} onChange={escribir("responsable")} /></Campo>
          <Campo etiqueta="Teléfono" id="al_tel"><input id="al_tel" type="tel" maxLength={40} value={form.telefono} onChange={escribir("telefono")} /></Campo>
          <Campo etiqueta="Correo" id="al_mail"><input id="al_mail" type="email" maxLength={200} value={form.email} onChange={escribir("email")} /></Campo>
          <Campo etiqueta="Horario de carga y descarga" id="al_hor" ancho={6}><input id="al_hor" maxLength={120} value={form.horario} onChange={escribir("horario")} /></Campo>
        </div>
      ),
    },
    {
      id: "uso", titulo: "Uso",
      contenido: (
        <div className="rejilla">
          <div className="campo campo-casilla ancho-6">
            <label className="casilla" htmlFor="al_ventas">
              <input id="al_ventas" type="checkbox" checked={form.sirveVentas && form.tipo !== "Transito"} disabled={form.tipo === "Transito"} onChange={(e) => poner("sirveVentas", e.target.checked)} />
              Se sirve a los clientes desde aquí
            </label>
            <p className="nota-campo">Sin marcar (un taller, un almacén de materia prima), lo que hay cuenta en las existencias, pero no se ofrece ni se reserva para vender.</p>
          </div>
          {actual && (
            <Campo etiqueta="Ubicación de entrada" id="al_entrada">
              <select id="al_entrada" value={form.ubicacionEntradaId} onChange={(e) => poner("ubicacionEntradaId", e.target.value)}>
                <option value="">Ninguna</option>
                {ubicaciones.filter((u) => u.id === form.ubicacionEntradaId || ubicacionesDeEntrada([u]).length > 0).map((u) => <option key={u.id} value={u.id}>{nombreUbicacion(u)}</option>)}
              </select>
              <p className="nota-campo">Adonde va lo que llega sin ubicación y sin una habitual en su artículo.</p>
            </Campo>
          )}
          {(centros.length > 0 || form.centroCosteId) && (
            <Campo etiqueta="Centro de coste" id="al_centro">
              <SelectorCentroCoste id="al_centro" centros={centros} valor={form.centroCosteId} onCambio={(v) => poner("centroCosteId", v)} vacio="Ninguno" />
              <p className="nota-campo">Se propone en lo que se consume aquí, si el artículo no tiene el suyo.</p>
            </Campo>
          )}
          {(!actual || actual.esPropio) && (
            <Campo etiqueta="Cuenta de existencias" id="al_cuenta">
              <input id="al_cuenta" className="mono" inputMode="numeric" maxLength={12} value={form.cuentaExistencias} onChange={escribir("cuentaExistencias")} />
              <p className="nota-campo">La de lo que hay aquí, si se lleva aparte. Vacía, la de cada artículo.</p>
            </Campo>
          )}
          {!actual ? (
            <div className="campo campo-casilla ancho-6">
              <label className="casilla" htmlFor="al_comp"><input id="al_comp" type="checkbox" checked={form.esCompartido} onChange={(e) => poner("esCompartido", e.target.checked)} /> Lo usan todas las empresas del grupo</label>
            </div>
          ) : (
            <div className="campo ancho-6">
              <p className="nota-campo">
                {!actual.esPropio ? "Lo comparte otra empresa del grupo. Cada una ve solo sus existencias." : actual.esCompartido ? "Lo usan todas las empresas del grupo. Cada una ve solo sus existencias." : "Solo lo usa esta empresa."}
                {actual.esPropio && puede && <> <button type="button" className="enlace" onClick={() => setDialogo("compartir")}>{actual.esCompartido ? "Dejar de compartirlo" : "Compartirlo con el grupo"}</button></>}
              </p>
            </div>
          )}
        </div>
      ),
    },
    ...(actual ? [
      {
        id: "ubicaciones", titulo: actual.ubicaciones > 0 ? `Ubicaciones (${actual.ubicaciones})` : "Ubicaciones",
        contenido: <UbicacionesDeAlmacen almacen={actual} puede={puede} onCambio={(cuantas) => { setActual((a) => a && { ...a, ubicaciones: cuantas }); leerUbicaciones(); onCambio(); }} />,
      },
      { id: "existencias", titulo: "Existencias", contenido: <ContenidoDeAlmacen almacenId={actual.id} /> },
    ] : []),
  ];

  return (
    <>
      <Ficha titulo={actual ? actual.nombre : "Nuevo almacén"} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={acciones || undefined}
        soloLectura={!puede} inicial={pestana} />
      {dialogo === "bloquear" && actual && (
        <DialogoMotivo titulo={`Bloquear «${actual.nombre}»`} textoAceptar="Bloquear" onCancelar={() => setDialogo(null)} onAceptar={(motivo) => hacer(() => api.post(`${ruta}/bloquear`, { motivo }))}>
          No entrará nada, y lo que hay ni se servirá ni se reservará. A mano se podrá sacar, traspasar y contar.
        </DialogoMotivo>
      )}
      {dialogo === "baja" && actual && (
        <Confirmacion titulo={`Dar de baja «${actual.nombre}»`} textoAceptar="Dar de baja" onAceptar={() => hacer(() => api.post(`${ruta}/baja`))} onCancelar={() => setDialogo(null)}>
          Deja de poder elegirse. Tiene que estar vacío y sin reservas. Se conservan sus movimientos y se puede reactivar.
        </Confirmacion>
      )}
      {dialogo === "eliminar" && actual && (
        <Confirmacion titulo={`Eliminar «${actual.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
          Se borran la ficha y sus ubicaciones. Solo es posible si no se ha usado nunca; si ya tiene movimientos, dalo de baja.
        </Confirmacion>
      )}
      {dialogo === "compartir" && actual && (
        <Confirmacion titulo={actual.esCompartido ? `Dejar de compartir «${actual.nombre}»` : `Compartir «${actual.nombre}» con el grupo`} textoAceptar={actual.esCompartido ? "Dejar de compartir" : "Compartir"}
          onAceptar={() => hacer(() => api.put(`${ruta}/compartir`, { compartido: !actual.esCompartido }))} onCancelar={() => setDialogo(null)}>
          {actual.esCompartido ? "Solo lo usará esta empresa. No se puede si otra tiene mercancía dentro." : "Todas las empresas del grupo podrán guardar y sacar su mercancía de aquí. Cada una ve solo la suya."}
        </Confirmacion>
      )}
      {dialogo && typeof dialogo === "object" && <Confirmacion titulo="No se ha podido hacer" onCancelar={() => setDialogo(null)}>{dialogo.mensaje}</Confirmacion>}
    </>
  );
}
