import { useEffect, useMemo, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { CamposDetalleCargo, queSeDice } from "../components/CamposDetalleCargo";
import { BuscadorArticulo } from "../components/BuscadorArticulo";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { Elegir } from "../components/CargosDocumento";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { NombresEnIdiomas } from "../components/NombresEnIdiomas";
import { SelectorIva } from "../components/SelectorIva";
import {
  admiteAlcance, ALCANCES_CARGO, CONCEPTOS_VENTA, cuandoSeAplica, cuerpoCargoDefecto, enLaCompra, esDeLinea, formularioCargo, terceroDe, type AlcanceCargo, type AmbitoCargo, type CargoDefecto, type ModuloConceptos,
} from "../lib/cargosDefecto";
import { BASES_CARGO, CALCULOS_CARGO, conDestino, cuantoEs, REPARTOS_CARGO, vaEnLaMercancia } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import type { Familia } from "../lib/familias";
import { impuestosDeCompra, impuestosDeVenta, useImpuestos } from "../lib/impuestos";
import type { TipoTercero } from "../lib/tiposTercero";

interface Props {
  /** De venta, si no se dice. */
  modulo?: ModuloConceptos;
  /** El que se cambia; null para uno nuevo. */
  cargo: CargoDefecto | null;
  onCerrar: () => void;
  /** Guardado o eliminado: la ficha se cierra. */
  onGuardado: (cargo: CargoDefecto | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta: hay que refrescar la lista. */
  onCambio: () => void;
  pestana?: string;
}

interface Elegido { id: string; nombre: string; codigo?: string | null }

/** Un concepto adicional que la empresa aplica siempre, o que guarda para elegirlo: cuánto es, si va en el precio, aparte o solo al coste, a qué clientes o proveedores, a quién se le paga y en qué cuenta va. */
export function FichaCargoDefecto({ modulo = CONCEPTOS_VENTA, cargo, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const { compra, api: ruta, tercero: { nombre: quien, clase, api: rutaTercero } } = modulo;
  const { impuestos, general } = useImpuestos();
  const [activo, setActivo] = useState(cargo?.activo ?? true);
  const [form, setForm] = useState(() => formularioCargo(cargo, ""));
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [tercero, setTercero] = useState<Elegido | null>(null);
  const [eliminando, setEliminando] = useState(false);
  const susImpuestos = useMemo(() => (compra ? impuestosDeCompra : impuestosDeVenta)(impuestos), [compra, impuestos]);
  const deLinea = esDeLinea(form);
  const nota = (compra ? enLaCompra : cuandoSeAplica)({ ...form, deLinea });
  const set = <K extends keyof typeof form>(campo: K, valor: (typeof form)[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  // Sin decir otro, es el de la línea en la que entre o, al comprar, el que corresponda al proveedor de cada pedido.
  const codigoIva = form.codigoIva || (compra || deLinea ? "" : general);

  useEffect(() => {
    api.get<TipoTercero[]>(`/tipos-tercero?ambito=${clase}&soloActivos=true`).then((l) => setTipos(Array.isArray(l) ? l : [])).catch(() => setTipos([]));
  }, [clase]);
  useEffect(() => {
    api.get<Familia[]>("/familias").then((l) => setFamilias(Array.isArray(l) ? l : [])).catch(() => setFamilias([]));
  }, []);
  // Uno nuevo se aplica después de los que ya hay.
  useEffect(() => {
    if (!cargo) api.get<CargoDefecto[]>(ruta).then((l) => setForm((f) => (f.orden ? f : { ...f, orden: String(Math.max(0, ...(Array.isArray(l) ? l : []).map((c) => c.orden)) + 10) }))).catch(() => undefined);
  }, [cargo, ruta]);
  useEffect(() => {
    if (terceroDe(cargo)) api.get<Elegido>(`${rutaTercero}/${terceroDe(cargo)}`).then(setTercero).catch(() => undefined);
  }, [cargo, rutaTercero]);

  async function guardar() {
    if (form.ambito === `Tipo${clase}` && !form.tipo) throw new ErrorFicha(`Selecciona el tipo de ${quien}.`, "a-quien");
    if (form.ambito === clase && !form.terceroId) throw new ErrorFicha(`Selecciona el ${quien}.`, "a-quien");
    if (deLinea && !(form.alcance === "Articulo" ? form.productoId : form.familiaId)) throw new ErrorFicha(`Selecciona ${form.alcance === "Articulo" ? "el artículo" : "la familia"}.`, "a-quien");
    const cuerpo = cuerpoCargoDefecto({ ...form, codigoIva }, modulo);
    try {
      const guardado = cargo ? await api.put<CargoDefecto>(`${ruta}/${cargo.id}`, cuerpo) : await api.post<CargoDefecto>(ruta, cuerpo);
      onGuardado(guardado, cargo ? "Cambios guardados." : form.ambito === "AMano" ? `«${cuerpo.concepto}» disponible en los documentos.` : `«${cuerpo.concepto}» se aplica desde hoy.`);
    } catch (e) {
      const codigo = (e as { codigo?: string })?.codigo ?? "";
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", /^cargo\.(cuenta|acreedor)_/.test(codigo) ? "interno" : /^cargo\.(tipo_)?(cliente|proveedor|articulo|familia)_/.test(codigo) ? "a-quien" : "datos");
    }
  }
  const elegir = (t: Elegido) => { setTercero(t); set("terceroId", t.id); };
  async function activar(si: boolean) {
    await api.put(`${ruta}/${cargo!.id}/activo`, { activo: si });
    setActivo(si);
    onCambio();
  }
  async function eliminar() {
    await api.del(`${ruta}/${cargo!.id}`);
    onGuardado(undefined, `«${cargo!.concepto}» se ha eliminado.`);
  }

  const pestanas = [
    {
      id: "datos", titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Concepto" id="cd_concepto" ancho={4} obligatorio><input id="cd_concepto" maxLength={200} value={form.concepto} onChange={(e) => set("concepto", e.target.value)} /></Campo>
          <Campo etiqueta="Tipo" id="cd_signo" ancho={2}><Elegir id="cd_signo" valor={form.esAbono ? "abono" : "cargo"} opciones={form.destino === "Suplido" ? [{ valor: "cargo", nombre: "Incremento" }] : [{ valor: "cargo", nombre: "Incremento" }, { valor: "abono", nombre: "Descuento" }]} onCambio={(v) => set("esAbono", v === "abono")} /></Campo>
          <Campo etiqueta="Valor" id="cd_valor" ancho={2} obligatorio><input id="cd_valor" type="number" step="any" min={0} value={form.valor} onChange={(e) => set("valor", e.target.value)} /></Campo>
          <Campo etiqueta="Cálculo" id="cd_calculo" ancho={2}><Elegir id="cd_calculo" valor={form.calculo} opciones={form.destino === "Suplido" ? CALCULOS_CARGO.slice(0, 1) : CALCULOS_CARGO} onCambio={(v) => set("calculo", v)} /></Campo>
          <Campo etiqueta="Orden de aplicación" id="cd_orden" ancho={2}><input id="cd_orden" type="number" step={1} min={0} value={form.orden} onChange={(e) => set("orden", e.target.value)} /></Campo>
          <Campo etiqueta="Destino" id="cd_destino" ancho={3}><Elegir id="cd_destino" valor={form.destino} opciones={modulo.destinos} onCambio={(v) => setForm((f) => ({ ...f, ...conDestino(v) }))} /></Campo>
          {form.destino === "Aparte" && <Campo etiqueta="Impuesto" id="cd_iva" ancho={3}><SelectorIva id="cd_iva" valor={codigoIva} opciones={susImpuestos} vacio={deLinea ? "Según línea" : compra ? "Según proveedor" : undefined} onCambio={(v) => set("codigoIva", v)} /></Campo>}
          {form.calculo === "Importe" && vaEnLaMercancia(form) && !deLinea && <Campo etiqueta="Entre las líneas" id="cd_reparto" ancho={3}><Elegir id="cd_reparto" valor={form.reparto} opciones={REPARTOS_CARGO} onCambio={(v) => set("reparto", v)} /></Campo>}
          {form.calculo === "Porcentaje" && <Campo etiqueta="Base de cálculo" id="cd_base" ancho={3}><Elegir id="cd_base" valor={form.base} opciones={BASES_CARGO} onCambio={(v) => set("base", v)} /></Campo>}
          {(compra ? form.destino !== "SoloCoste" : !vaEnLaMercancia(form)) && <NombresEnIdiomas id="cd_concepto" que="Concepto" valor={form.conceptoEnIdiomas} maxLength={200} onCambio={(v) => set("conceptoEnIdiomas", v)} />}
          {nota && <p className="nota-campo nota-fila" role="note">{nota}</p>}
        </div>
      ),
    },
    {
      id: "a-quien", titulo: "Ámbito",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Aplicación" id="cd_ambito" ancho={3}><Elegir<AmbitoCargo> id="cd_ambito" valor={form.ambito} opciones={modulo.ambitos} onCambio={(v) => set("ambito", v)} /></Campo>
          {form.ambito === `Tipo${clase}` && (
            <Campo etiqueta={`Tipo de ${quien}`} id="cd_tipo" ancho={3} obligatorio>
              <SelectorMaestro id="cd_tipo" valor={form.tipo} onCambio={(v) => set("tipo", v)} opciones={[...new Set([...tipos.map((t) => t.nombre), form.tipo].filter(Boolean))].map((nombre) => ({ id: nombre, nombre, activo: true }))} />
            </Campo>
          )}
          {form.ambito === clase && (form.terceroId ? (
            <p className="elegido-documento campo ancho-6">
              <span>{clase}</span> <strong><Enlace a={`${rutaTercero}/${form.terceroId}`}>{tercero?.nombre ?? "Ver ficha"}</Enlace></strong> <span className="mono">{tercero?.codigo}</span>
              <button type="button" className="btn small ghost" onClick={() => { setTercero(null); set("terceroId", ""); }}>Cambiar</button>
            </p>
          ) : <Campo etiqueta={clase} id="cd_tercero" ancho={3} obligatorio>{compra ? <BuscadorProveedor id="cd_tercero" onElegir={elegir} /> : <BuscadorCliente id="cd_tercero" onElegir={elegir} />}</Campo>)}
          {admiteAlcance(form) && <Campo etiqueta="Alcance" id="cd_alcance" ancho={3}><Elegir<AlcanceCargo> id="cd_alcance" valor={form.alcance} opciones={ALCANCES_CARGO} onCambio={(v) => set("alcance", v)} /></Campo>}
          {deLinea && form.alcance === "Familia" && (
            <Campo etiqueta="Familia" id="cd_familia" ancho={3} obligatorio>
              <SelectorMaestro id="cd_familia" valor={form.familiaId} onCambio={(v) => set("familiaId", v)}
                opciones={familias.length > 0 || !form.familiaId ? familias.map((f) => ({ id: f.id, nombre: f.rutaCompleta, activo: f.activo })) : [{ id: form.familiaId, nombre: form.familiaNombre ?? "", activo: true }]} />
            </Campo>
          )}
          {deLinea && form.alcance === "Articulo" && (form.productoId ? (
            <p className="elegido-documento campo ancho-6">
              <span>Artículo</span> <strong><Enlace a={`/articulos/${form.productoId}`}>{form.productoNombre || "Ver ficha"}</Enlace></strong>
              <button type="button" className="btn small ghost" onClick={() => set("productoId", "")}>Cambiar</button>
            </p>
          ) : <Campo etiqueta="Artículo" id="cd_articulo" ancho={3} obligatorio><BuscadorArticulo id="cd_articulo" uso={compra ? "Compra" : "Venta"} onElegir={(a) => setForm((f) => ({ ...f, productoId: a.id, productoNombre: a.nombre }))} /></Campo>)}
          <p className="nota-campo nota-fila" role="note">
            {form.ambito === "AMano" ? "No se aplica automáticamente. Disponible en «Añadir concepto guardado» de los documentos." : `Cada ${quien} recibe los generales, los de su tipo y los propios. Se pueden modificar o quitar en cada documento.`}
          </p>
        </div>
      ),
    },
    ...(compra && form.destino === "EnElPrecio" ? [] : [{
      id: "interno", titulo: compra ? queSeDice(form, true) : "Acreedor y cuenta",
      contenido: (
        <>
          <CamposDetalleCargo id="cd" deSiempre compra={compra} valor={form} onCambio={(detalle) => setForm((f) => ({ ...f, ...detalle }))} />
          <p className="nota-campo nota-fila" role="note">
            {form.destino === "Aparte" ? "Sin cuenta, se aplican las reglas de contabilización. " : form.destino === "EnElPrecio" ? "Dentro del precio, se usa la cuenta de cada artículo. " : form.destino === "Suplido" ? "Un suplido no es un ingreso: salda la cuenta de su pago. " : ""}
            {(!compra || form.destino === "SoloCoste") && <>Detalle por acreedor en <Enlace a="/cargos-acreedor">Conceptos por acreedor</Enlace>.</>}
          </p>
        </>
      ),
    }]),
  ];
  return (
    <>
      <Ficha titulo={cargo ? cargo.concepto : "Nuevo concepto adicional"} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined}
        subtitulo={cargo ? <><span>{cuantoEs(cargo)}</span>{!activo && <span className="pill err">Desactivado</span>}</> : undefined}
        acciones={cargo ? (
          <>
            <AccionActivar activo={activo} onHacer={activar} />
            <button type="button" className="btn small terciario peligro" onClick={() => setEliminando(true)}>Eliminar</button>
          </>
        ) : undefined} />
      {eliminando && (
        <Confirmacion titulo={`Eliminar «${cargo!.concepto}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setEliminando(false)}>
          Deja de aplicarse a documentos nuevos. Los existentes no cambian.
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
