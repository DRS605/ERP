import { useEffect, useMemo, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { CamposDetalleCargo } from "../components/CamposDetalleCargo";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { Elegir } from "../components/CargosDocumento";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { NombresEnIdiomas } from "../components/NombresEnIdiomas";
import { SelectorIva } from "../components/SelectorIva";
import { AMBITOS_CARGO, cuandoSeAplica, cuerpoCargoDefecto, formularioCargo, type AmbitoCargo, type CargoDefecto } from "../lib/cargosDefecto";
import { BASES_CARGO, CALCULOS_CARGO, conDestino, cuantoEs, DESTINOS_CARGO, REPARTOS_CARGO, vaEnLaMercancia } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { impuestosDeVenta, useImpuestos } from "../lib/impuestos";
import type { Cliente } from "../lib/tipos";
import type { TipoTercero } from "../lib/tiposTercero";

interface Props {
  /** El que se cambia; null para uno nuevo. */
  cargo: CargoDefecto | null;
  onCerrar: () => void;
  /** Guardado o eliminado: la ficha se cierra. */
  onGuardado: (cargo: CargoDefecto | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta: hay que refrescar la lista. */
  onCambio: () => void;
  pestana?: string;
}

/** Un cargo o abono que la empresa aplica siempre, o que guarda para elegirlo: cuánto es, si va en el precio, aparte o solo al coste, a qué clientes, a quién se le paga y en qué cuenta va. */
export function FichaCargoDefecto({ cargo, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const { impuestos, general } = useImpuestos();
  const [activo, setActivo] = useState(cargo?.activo ?? true);
  const [form, setForm] = useState(() => formularioCargo(cargo, ""));
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  const [cliente, setCliente] = useState<Pick<Cliente, "id" | "nombre" | "codigo"> | null>(null);
  const [eliminando, setEliminando] = useState(false);
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  const set = <K extends keyof typeof form>(campo: K, valor: (typeof form)[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const codigoIva = form.codigoIva || general;

  useEffect(() => {
    api.get<TipoTercero[]>("/tipos-tercero?ambito=Cliente&soloActivos=true").then((l) => setTipos(Array.isArray(l) ? l : [])).catch(() => setTipos([]));
  }, []);
  // Uno nuevo se aplica después de los que ya hay.
  useEffect(() => {
    if (!cargo) api.get<CargoDefecto[]>("/parametros/cargos-defecto").then((l) => setForm((f) => (f.orden ? f : { ...f, orden: String(Math.max(0, ...(Array.isArray(l) ? l : []).map((c) => c.orden)) + 10) }))).catch(() => undefined);
  }, [cargo]);
  useEffect(() => {
    if (cargo?.clienteDestinoId) api.get<Cliente>(`/clientes/${cargo.clienteDestinoId}`).then(setCliente).catch(() => undefined);
  }, [cargo]);

  async function guardar() {
    if (form.ambito === "TipoCliente" && !form.tipoCliente) throw new ErrorFicha("Elige el tipo de cliente.", "a-quien");
    if (form.ambito === "Cliente" && !form.clienteId) throw new ErrorFicha("Elige el cliente.", "a-quien");
    const cuerpo = { ...cuerpoCargoDefecto(form), codigoIva };
    try {
      const guardado = cargo ? await api.put<CargoDefecto>(`/parametros/cargos-defecto/${cargo.id}`, cuerpo) : await api.post<CargoDefecto>("/parametros/cargos-defecto", cuerpo);
      onGuardado(guardado, cargo ? "Cambios guardados." : form.ambito === "AMano" ? `«${cuerpo.concepto}» ya se puede elegir en los documentos.` : `«${cuerpo.concepto}» se aplicará desde ahora.`);
    } catch (e) {
      const codigo = (e as { codigo?: string })?.codigo ?? "";
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", /^cargo\.(cuenta|acreedor)_/.test(codigo) ? "interno" : "datos");
    }
  }
  async function activar(si: boolean) {
    await api.put(`/parametros/cargos-defecto/${cargo!.id}/activo`, { activo: si });
    setActivo(si);
    onCambio();
  }
  async function eliminar() {
    await api.del(`/parametros/cargos-defecto/${cargo!.id}`);
    onGuardado(undefined, `«${cargo!.concepto}» se ha eliminado.`);
  }

  const pestanas = [
    {
      id: "datos", titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Concepto" id="cd_concepto" ancho={4} obligatorio><input id="cd_concepto" maxLength={200} value={form.concepto} onChange={(e) => set("concepto", e.target.value)} /></Campo>
          <Campo etiqueta="Suma o resta" id="cd_signo" ancho={2}><Elegir id="cd_signo" valor={form.esAbono ? "abono" : "cargo"} opciones={form.destino === "Suplido" ? [{ valor: "cargo", nombre: "Cargo" }] : [{ valor: "cargo", nombre: "Cargo" }, { valor: "abono", nombre: "Abono" }]} onCambio={(v) => set("esAbono", v === "abono")} /></Campo>
          <Campo etiqueta="Valor" id="cd_valor" ancho={2} obligatorio><input id="cd_valor" type="number" step="any" min={0} value={form.valor} onChange={(e) => set("valor", e.target.value)} /></Campo>
          <Campo etiqueta="Cómo se calcula" id="cd_calculo" ancho={2}><Elegir id="cd_calculo" valor={form.calculo} opciones={form.destino === "Suplido" ? CALCULOS_CARGO.slice(0, 1) : CALCULOS_CARGO} onCambio={(v) => set("calculo", v)} /></Campo>
          <Campo etiqueta="Orden en que se aplica" id="cd_orden" ancho={2}><input id="cd_orden" type="number" step={1} min={0} value={form.orden} onChange={(e) => set("orden", e.target.value)} /></Campo>
          <Campo etiqueta="A dónde va" id="cd_destino" ancho={3}><Elegir id="cd_destino" valor={form.destino} opciones={DESTINOS_CARGO} onCambio={(v) => setForm((f) => ({ ...f, ...conDestino(v) }))} /></Campo>
          {form.destino === "Aparte" && <Campo etiqueta="Impuesto" id="cd_iva" ancho={3}><SelectorIva id="cd_iva" valor={codigoIva} opciones={deVenta} onCambio={(v) => set("codigoIva", v)} /></Campo>}
          {form.calculo === "Importe" && vaEnLaMercancia(form) && <Campo etiqueta="Entre las líneas" id="cd_reparto" ancho={3}><Elegir id="cd_reparto" valor={form.reparto} opciones={REPARTOS_CARGO} onCambio={(v) => set("reparto", v)} /></Campo>}
          {form.calculo === "Porcentaje" && <Campo etiqueta="Sobre qué se calcula" id="cd_base" ancho={3}><Elegir id="cd_base" valor={form.base} opciones={BASES_CARGO} onCambio={(v) => set("base", v)} /></Campo>}
          {!vaEnLaMercancia(form) && <NombresEnIdiomas id="cd_concepto" que="Concepto" valor={form.conceptoEnIdiomas} maxLength={200} onCambio={(v) => set("conceptoEnIdiomas", v)} />}
          <p className="nota-campo nota-fila" role="note">{cuandoSeAplica(form)}</p>
        </div>
      ),
    },
    {
      id: "a-quien", titulo: "A quién se aplica",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Se aplica" id="cd_ambito" ancho={3}><Elegir<AmbitoCargo> id="cd_ambito" valor={form.ambito} opciones={AMBITOS_CARGO} onCambio={(v) => set("ambito", v)} /></Campo>
          {form.ambito === "TipoCliente" && (
            <Campo etiqueta="Tipo de cliente" id="cd_tipo" ancho={3} obligatorio>
              <SelectorMaestro id="cd_tipo" valor={form.tipoCliente} onCambio={(v) => set("tipoCliente", v)} opciones={[...new Set([...tipos.map((t) => t.nombre), form.tipoCliente].filter(Boolean))].map((nombre) => ({ id: nombre, nombre, activo: true }))} />
            </Campo>
          )}
          {form.ambito === "Cliente" && (form.clienteId ? (
            <p className="elegido-documento campo ancho-6">
              <span>Cliente</span> <strong><Enlace a={`/clientes/${form.clienteId}`}>{cliente?.nombre ?? "Ver su ficha"}</Enlace></strong> <span className="mono">{cliente?.codigo}</span>
              <button type="button" className="btn small ghost" onClick={() => { setCliente(null); set("clienteId", ""); }}>Cambiar</button>
            </p>
          ) : <Campo etiqueta="Cliente" id="cd_cliente" ancho={3} obligatorio><BuscadorCliente id="cd_cliente" onElegir={(c) => { setCliente(c); set("clienteId", c.id); }} /></Campo>)}
          <p className="nota-campo nota-fila" role="note">
            {form.ambito === "AMano" ? "No se pone solo: sale en «Añadir uno guardado» al escribir los cargos y abonos de un documento." : "A un cliente le llegan los de todos, los de su tipo y los suyos. En cada documento se pueden cambiar o quitar."}
          </p>
        </div>
      ),
    },
    {
      id: "interno", titulo: "Acreedor y cuenta",
      contenido: (
        <>
          <CamposDetalleCargo id="cd" deSiempre valor={form} onCambio={(detalle) => setForm((f) => ({ ...f, ...detalle }))} />
          <p className="nota-campo nota-fila" role="note">
            {form.destino === "Aparte" ? "Sin cuenta, va a la que digan las reglas de contabilización. " : form.destino === "EnElPrecio" ? "Dentro del precio va a la cuenta de cada artículo. " : form.destino === "Suplido" ? "Un suplido no es un ingreso: salda la cuenta en la que se apuntó al pagarlo. " : ""}
            Lo de cada acreedor se ve en <Enlace a="/cargos-acreedor">Cargos por acreedor</Enlace>.
          </p>
        </>
      ),
    },
  ];
  return (
    <>
      <Ficha titulo={cargo ? cargo.concepto : "Nuevo cargo o abono"} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined}
        subtitulo={cargo ? <><span>{cuantoEs(cargo)}</span>{!activo && <span className="pill err">Desactivado</span>}</> : undefined}
        acciones={cargo ? (
          <>
            <AccionActivar activo={activo} onHacer={activar} />
            <button type="button" className="btn small terciario peligro" onClick={() => setEliminando(true)}>Eliminar</button>
          </>
        ) : undefined} />
      {eliminando && (
        <Confirmacion titulo={`Eliminar «${cargo!.concepto}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setEliminando(false)}>
          Deja de aplicarse a los documentos nuevos. Los que ya lo llevan se quedan como están.
        </Confirmacion>
      )}
    </>
  );
}

function AccionActivar({ activo, onHacer }: { activo: boolean; onHacer: (si: boolean) => Promise<void> }) {
  const [error, setError] = useState("");
  return (
    <>
      {error && <span className="ayuda-error" role="alert">{error}</span>}
      <button type="button" className="btn small terciario" onClick={() => { setError(""); onHacer(!activo).catch((e: Error) => setError(e.message)); }}>{activo ? "Desactivar" : "Activar"}</button>
    </>
  );
}
