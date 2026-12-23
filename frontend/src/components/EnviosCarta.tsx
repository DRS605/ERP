import type { ReactNode } from "react";
import { documentoDe, kilos, leerNumero, PORTES, type FilaMercancia, type FormularioCarta, type FormularioEnvio } from "../lib/cartasPorte";
import { cantidad } from "../lib/format";
import type { Cliente, CondicionPortes } from "../lib/tipos";
import { Campo, SelectorMaestro } from "./Ficha";
import { MercanciasCarta } from "./MercanciasCarta";

export interface CamposEnvio {
  envio: FormularioEnvio;
  /** Su número, si la carta lleva varios. */
  n?: number;
  clientes: Cliente[];
  onCliente: (id: string) => void;
  onCambio: (cambio: Partial<FormularioEnvio>) => void;
}

/** A quién se entrega: un cliente, con los datos de su ficha, o alguien escrito a mano. */
export function DestinatarioEnvio({ envio: e, n, clientes, onCliente, onCambio, children }: CamposEnvio & { children?: ReactNode }) {
  const id = (campo: string) => `cp_${campo}${n ? `_${n}` : ""}`;
  const deFicha = !!e.destinatarioClienteId;
  return (
    <>
      <Campo etiqueta="Cliente" id={id("cliente")} ancho={4}>
        <SelectorMaestro id={id("cliente")} valor={e.destinatarioClienteId} opciones={clientes} onCambio={onCliente} vacioTexto="Otro destinatario: escribir sus datos" />
      </Campo>
      {children}
      {!deFicha && (
        <Campo etiqueta="Nombre o razón social" id={id("dest_nombre")} ancho={4}>
          <input id={id("dest_nombre")} maxLength={200} value={e.destinatarioNombre} onChange={(x) => onCambio({ destinatarioNombre: x.target.value })} />
        </Campo>
      )}
      <Campo etiqueta="NIF" id={id("dest_nif")}>
        <input id={id("dest_nif")} className="mono" maxLength={25} value={e.destinatarioNif} readOnly={deFicha} onChange={(x) => onCambio({ destinatarioNif: x.target.value })} />
      </Campo>
      <Campo etiqueta="Domicilio" id={id("dest_dom")} ancho={deFicha ? 4 : 6}>
        <input id={id("dest_dom")} maxLength={200} value={e.destinatarioDomicilio} readOnly={deFicha} onChange={(x) => onCambio({ destinatarioDomicilio: x.target.value })} />
      </Campo>
    </>
  );
}

interface Props {
  form: FormularioCarta;
  camposEnvio: (e: FormularioEnvio, n: number) => CamposEnvio;
  /** Las claves de los que se ven enteros. */
  abiertos: Set<string>;
  onAbrir: (cambio: (antes: Set<string>) => Set<string>) => void;
  onEnvios: (cambio: (envios: FormularioEnvio[]) => FormularioEnvio[]) => void;
  onLineas: (clave: string, cambio: (lineas: FilaMercancia[]) => FilaMercancia[]) => void;
  soloLectura: boolean;
  children?: ReactNode;
}

const suma = (lineas: FilaMercancia[], campo: "bultos" | "pesoKg") => lineas.reduce((s, l) => s + (leerNumero(l[campo]) || 0), 0);
const bultos = (n: number) => `${cantidad(n)} ${n === 1 ? "bulto" : "bultos"}`;

/**
 * Los envíos de un reparto. De cada uno se ve su documento, a quién va, dónde y cuánto lleva; al abrirlo se corrigen su destinatario, su destino y su
 * mercancía. El origen, la entrega y los portes solo se escriben si no son los de la carta.
 */
export function EnviosCarta({ form, camposEnvio, abiertos, onAbrir, onEnvios, onLineas, soloLectura, children }: Props) {
  const alternar = (clave: string) => onAbrir((antes) => {
    const ahora = new Set(antes);
    if (!ahora.delete(clave)) ahora.add(clave);
    return ahora;
  });
  const mover = (i: number, a: number) => onEnvios((todos) => {
    const orden = [...todos];
    [orden[i], orden[a]] = [orden[a], orden[i]];
    return orden;
  });
  const lineas = form.envios.flatMap((e) => e.lineas);
  const deLaCarta = PORTES.find((p) => p.valor === form.portes)!.nombre.toLowerCase();

  return (
    <div className="envios-carta">
      {children}
      {form.envios.map((e, i) => {
        const n = i + 1;
        const abierto = abiertos.has(e.clave);
        const id = (campo: string) => `cp_${campo}_${n}`;
        const { onCambio, ...campos } = camposEnvio(e, n);
        return (
          <section key={e.clave} className="envio-carta" aria-label={`Envío ${n}`}>
            <header>
              <button type="button" className="envio-titulo" aria-expanded={abierto} onClick={() => alternar(e.clave)}>
                <span className="envio-numero">{n}</span>
                <span className="envio-quien">
                  <strong>{e.destinatarioNombre || "Sin destinatario"}</strong>
                  <span className="dato-menor">{e.lugarDestino || "Sin destino"}</span>
                </span>
                <span className="envio-documento">
                  {documentoDe(e)}
                  {e.referencia && <span className="dato-menor">Su ref. {e.referencia}</span>}
                </span>
                <span className="envio-carga">
                  {bultos(suma(e.lineas, "bultos"))}
                  <span className="dato-menor">{kilos(suma(e.lineas, "pesoKg"))}</span>
                </span>
              </button>
              {!soloLectura && (
                <span className="envio-acciones">
                  <button type="button" className="btn small ghost" aria-label={`Subir el envío ${n}`} disabled={i === 0} onClick={() => mover(i, i - 1)}>↑</button>
                  <button type="button" className="btn small ghost" aria-label={`Bajar el envío ${n}`} disabled={n === form.envios.length} onClick={() => mover(i, i + 1)}>↓</button>
                  <button type="button" className="btn small ghost" aria-label={`Quitar el envío ${n}`} onClick={() => onEnvios((todos) => todos.filter((x) => x.clave !== e.clave))}>Quitar</button>
                </span>
              )}
            </header>
            {abierto && (
              <div className="envio-cuerpo">
                <fieldset className="ficha-campos" disabled={soloLectura}>
                  <div className="rejilla">
                    <DestinatarioEnvio {...campos} onCambio={onCambio}>
                      <Campo etiqueta="Su pedido o referencia" id={id("ref")}>
                        <input id={id("ref")} maxLength={60} value={e.referencia} onChange={(x) => onCambio({ referencia: x.target.value })} />
                      </Campo>
                    </DestinatarioEnvio>
                    <Campo etiqueta="Lugar de destino (entrega)" id={id("destino")} ancho={6}>
                      <input id={id("destino")} maxLength={200} value={e.lugarDestino} onChange={(x) => onCambio({ lugarDestino: x.target.value })} />
                    </Campo>
                    <Campo etiqueta="Se carga en, si es otro sitio" id={id("origen")}>
                      <input id={id("origen")} maxLength={200} value={e.lugarOrigen} onChange={(x) => onCambio({ lugarOrigen: x.target.value })} />
                    </Campo>
                    <Campo etiqueta="Se entrega, si es otro día" id={id("entrega")}>
                      <input id={id("entrega")} type="date" min={form.fechaCarga || undefined} value={e.fechaEntrega} onChange={(x) => onCambio({ fechaEntrega: x.target.value })} />
                    </Campo>
                    <Campo etiqueta="Portes" id={id("portes")}>
                      <select id={id("portes")} value={e.portes} onChange={(x) => onCambio({ portes: x.target.value as CondicionPortes | "" })}>
                        <option value="">Los de la carta: {deLaCarta}</option>
                        {PORTES.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}
                      </select>
                    </Campo>
                  </div>
                </fieldset>
                <MercanciasCarta envio={n} lineas={e.lineas} onCambiar={(cambio) => onLineas(e.clave, cambio)} soloLectura={soloLectura} />
              </div>
            )}
          </section>
        );
      })}
      <p className="total-envios"><strong>Lleva el vehículo</strong> {bultos(suma(lineas, "bultos"))} · {kilos(suma(lineas, "pesoKg"))}</p>
    </div>
  );
}
