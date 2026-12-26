import { useEffect, useState } from "react";
import { fecha } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import { nombreViaEnvio } from "../lib/pedidosCompra";
import { conInvitado, ESTADOS_OFERTA, invitado, leerProveedoresDe, type Invitado, type Oferta, type ProveedorParaOferta } from "../lib/peticionesOferta";
import { BuscadorProveedor } from "./BuscadorProveedor";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { MenuFila } from "./MenuFila";

export type AccionOferta = "registrar" | "ver" | "enviar" | "marcar" | "imprimir" | "declinar" | "borrar";
interface Props {
  proveedores: Invitado[];
  /** Los artículos de la petición: con ellos se proponen proveedores. */
  articulos: string[];
  /** Sin ella no se cambian. */
  onCambio?: (cambio: (antes: Invitado[]) => Invitado[]) => void;
  /** De una guardada, lo que ha contestado cada uno. */
  ofertas?: Oferta[];
  /** Lo que se puede hacer con cada uno de una guardada. */
  onAccion?: (accion: AccionOferta, oferta: Oferta) => void;
  /** La petición sigue abierta y el usuario gestiona las compras. */
  puede?: boolean;
}

/** A qué proveedores se les pide oferta y, si ya se ha mandado, qué ha contestado cada uno. */
export function ProveedoresPeticion({ proveedores, articulos, onCambio, ofertas = [], onAccion, puede = false }: Props) {
  const [busquedas, setBusquedas] = useState(0);
  const [propuestos, setPropuestos] = useState<ProveedorParaOferta[]>([]);
  const clave = [...new Set(articulos)].sort().join(" ");
  const cambia = !!onCambio;
  useEffect(() => {
    if (!cambia) return;
    let vigente = true;
    void leerProveedoresDe(clave ? clave.split(" ") : []).then((l) => vigente && setPropuestos(l));
    return () => { vigente = false; };
  }, [clave, cambia]);

  const anadir = (nuevo: Invitado) => { onCambio?.((antes) => conInvitado(antes, nuevo)); setBusquedas((n) => n + 1); };
  const poner = (p: Invitado, cambio: Partial<Invitado>) => onCambio?.((antes) => antes.map((x) => (x.clave === p.clave ? { ...x, ...cambio } : x)));
  const faltan = propuestos.filter((x) => !proveedores.some((p) => p.proveedorId === x.id));
  const conEstado = ofertas.length > 0;

  return (
    <>
      {cambia && (
        <>
          <div className="rejilla anadir-lineas">
            <Campo etiqueta="Añadir un proveedor" id="pp_proveedor" ancho={4}><BuscadorProveedor key={busquedas} id="pp_proveedor" onElegir={(p) => anadir(invitado(p.id, p.nombre))} /></Campo>
            <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small secondary" onClick={() => onCambio?.((antes) => [...antes, invitado("", "")])}>Proveedor sin ficha</button></div>
          </div>
          {faltan.length > 0 && (
            <div className="proveedores-propuestos" role="group" aria-label="Proveedores de estos artículos">
              <span>Proveedores de estos artículos</span>
              {faltan.slice(0, 8).map((x) => (
                <button key={x.id} type="button" className="btn small ghost" onClick={() => anadir(invitado(x.id, x.nombre))}>+ {x.nombre}{x.articulos > 1 && ` · ${x.articulos} artículos`}</button>
              ))}
            </div>
          )}
        </>
      )}
      {proveedores.length === 0 ? <p className="vacio-ficha">Sin proveedores.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label="Proveedores">
            <thead><tr><th>Proveedor</th><th>Email</th>{conEstado && <><th>Situación</th><th>Oferta</th><th className="num">Importe</th></>}<th aria-label="Acciones" /></tr></thead>
            <tbody>
              {proveedores.map((p, i) => {
                const oferta = ofertas.find((o) => o.id === p.id);
                const nombre = p.nombre.trim() || `el proveedor ${i + 1}`;
                return (
                  <tr key={p.clave}>
                    <td data-titulo="Proveedor">
                      {p.proveedorId ? <Enlace a={`/proveedores/${p.proveedorId}`}>{p.nombre}</Enlace>
                        : cambia ? <input aria-label={`Nombre del proveedor ${i + 1}`} maxLength={200} autoFocus={!p.nombre} value={p.nombre} onChange={(e) => poner(p, { nombre: e.target.value })} /> : p.nombre}
                    </td>
                    <td data-titulo="Email">
                      {cambia ? <input className="email-proveedor" type="text" inputMode="email" aria-label={`Email de ${nombre}`} maxLength={300} value={p.email} placeholder={p.proveedorId ? "Según ficha" : undefined} onChange={(e) => poner(p, { email: e.target.value })} />
                        : p.email || (p.proveedorId ? "Según ficha" : "")}
                    </td>
                    {conEstado && <EstadoDeOferta oferta={oferta} />}
                    <td className="acciones-fila">
                      {oferta && onAccion && (
                        <>
                          {oferta.estado === "Recibida" ? <button type="button" className="btn small secondary" aria-label={`Oferta de ${nombre}`} onClick={() => onAccion(puede && !oferta.conPedidos ? "registrar" : "ver", oferta)}>{puede && !oferta.conPedidos ? "Modificar oferta" : "Consultar oferta"}</button>
                            : puede && <button type="button" className="btn small secondary" aria-label={`Registrar oferta de ${nombre}`} onClick={() => onAccion("registrar", oferta)}>Registrar oferta</button>}
                          <MenuFila etiqueta={`Acciones de ${nombre}`}>
                            {(cerrar) => {
                              const opcion = (accion: AccionOferta, texto: string) => <button key={accion} type="button" role="menuitem" onClick={() => { cerrar(); onAccion(accion, oferta); }}>{texto}</button>;
                              return (
                                <>
                                  {puede && opcion("enviar", oferta.enviadaEn ? "Enviar de nuevo" : "Enviar por correo")}
                                  {puede && opcion("marcar", "Registrar envío")}
                                  {opcion("imprimir", "Imprimir petición")}
                                  {puede && !oferta.conPedidos && oferta.estado !== "Declinada" && opcion("declinar", "No presenta oferta")}
                                  {puede && !oferta.conPedidos && (oferta.estado === "Recibida" || oferta.estado === "Declinada") && opcion("borrar", "Borrar respuesta")}
                                </>
                              );
                            }}
                          </MenuFila>
                        </>
                      )}
                      {cambia && <button type="button" className="btn small ghost" aria-label={`Quitar ${nombre}`} onClick={() => onCambio?.((antes) => antes.filter((x) => x.clave !== p.clave))}>Quitar</button>}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}

function EstadoDeOferta({ oferta: o }: { oferta: Oferta | undefined }) {
  if (!o) return <><td data-titulo="Situación" className="situacion-oferta"><span className="pill">Sin guardar</span></td><td /><td /></>;
  const estado = ESTADOS_OFERTA[o.estado];
  return (
    <>
      <td data-titulo="Situación" className="situacion-oferta">
        <div>
          <span className={`pill ${estado.clase}`}>{estado.nombre}</span>{o.desactualizada && <> <span className="pill warn">Petición modificada</span></>}
          {o.enviadaEn && <span className="dato-menor">Enviada el {fecha(o.enviadaEn)}{o.enviadaPor && ` · ${nombreViaEnvio(o.enviadaPor)}`}</span>}
          {o.motivoDeclinada && <span className="dato-menor dos-lineas">{o.motivoDeclinada}</span>}
        </div>
      </td>
      <td data-titulo="Oferta">
        {o.estado === "Recibida" && (
          <div>
            {[o.referencia, o.fecha && fecha(o.fecha)].filter(Boolean).join(" · ")}
            {o.validaHasta && <span className={`dato-menor${o.caducada ? " mal" : ""}`}>{o.caducada ? "Caducada el" : "Válida hasta el"} {fecha(o.validaHasta)}</span>}
            {!o.completa && <span className="dato-menor mal">Oferta parcial</span>}
          </div>
        )}
      </td>
      <td data-titulo="Importe" className="num">{o.estado === "Recibida" && dineroEn(o.divisa).dinero(o.total)}</td>
    </>
  );
}
