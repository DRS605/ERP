import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode, type SetStateAction } from "react";
import { useCargosDocumento } from "../lib/cargosVenta";
import { api } from "../lib/cliente";
import { eur } from "../lib/format";
import { useImpuestos } from "../lib/impuestos";
import { ivaDeLinea, lineasPorCalcular, type DocumentoRecuperable, type LineaEnAlbaran } from "../lib/lineasAlbaran";
import { useCambioDeDivisa, useMonedaDeVenta, useMonedaQueToca } from "../lib/moneda";
import { aQuienSeFactura, useCambioDePagador, usePagador } from "../lib/pagadorVenta";
import {
  conPropuestaDePresupuesto, cuerpoPresupuesto, faltaEnPresupuesto, lineasParaOtroCliente, propuestaDePresupuesto, SIN_PROPUESTA_PRESUPUESTO, situacionPresupuesto, type FormularioPresupuesto, type ParaPresupuesto, type Presupuesto,
} from "../lib/presupuestos";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import type { Cliente } from "../lib/tipos";
import { BuscadorCliente } from "./BuscadorCliente";
import { CamposEnvio, CamposNotas, useMaestrosVenta } from "./CabeceraVenta";
import { ClienteDocumento } from "./ClienteDocumento";
import { CamposPresupuesto } from "./DatosPresupuesto";
import { useDireccionesEnvio } from "./DireccionEnvio";
import { usePersonas } from "./DatosPedido";
import { EnCurso } from "./DocumentoLeido";
import { Campo, ErrorFicha, type Pestana } from "./Ficha";
import { LineasVenta } from "./LineasVenta";

/** Un presupuesto no sale de otro documento. */
const SIN_DOCUMENTOS: DocumentoRecuperable[] = [];
const leerPara = (clienteId: string) => api.get<ParaPresupuesto>(`/presupuestos/nuevo?clienteId=${clienteId}`);

/**
 * Un presupuesto que se está haciendo o cambiando: para quién, lo habitual en ese cliente, la cabecera, las líneas y los cargos y abonos.
 * @param activo Se puede cambiar: se leen los maestros en los que se elige.
 * @param suyo El presupuesto guardado y de quién es. Lo que propone la ficha de su cliente solo se pone si se cambia de cliente.
 * @param opciones.copia Se copia otro: la moneda es la de aquel.
 */
export function useEdicionPresupuesto(activo: boolean, inicial: () => FormularioPresupuesto, suyo?: Pick<Presupuesto, "id" | "clienteId" | "facturarAId" | "facturarANombre" | "formaPagoCliente" | "fecha" | "divisa" | "cambio" | "cambioPactado">, { copia = false } = {}) {
  const [cliente, setCliente] = useState<Cliente | null>(null);
  const [para, setPara] = useState<ParaPresupuesto | null>(null);
  const [form, setForm] = useState<FormularioPresupuesto>(inicial);
  const [eligiendo, setEligiendo] = useState(!suyo);
  const [error, setError] = useState("");
  const maestros = useMaestrosVenta(activo);
  const { impuestos } = useImpuestos(activo);
  const tiposIva = useTiposIvaEmpresa(activo);
  const pagador = usePagador(activo ? form.facturarAId : "", cliente, tiposIva, para ? { otro: para.propuesta.facturarA, formaPago: para.propuesta.formaPago?.nombre }
    : suyo ? { otro: suyo.facturarAId ? { id: suyo.facturarAId, nombre: suyo.facturarANombre ?? "" } : null, formaPago: suyo.formaPagoCliente } : null);
  const { ivaRegimen } = pagador;
  const direcciones = useDireccionesEnvio(activo ? cliente?.sujetoId : null);
  const personas = usePersonas(activo ? cliente?.sujetoId : null);

  const suIva = (l: LineaEnAlbaran) => ivaDeLinea(l, impuestos, ivaRegimen);
  const moneda = useMonedaDeVenta(form, form.fecha, suyo);
  const cargos = useCargosDocumento({ clienteId: cliente?.id ?? "", facturarAId: aQuienSeFactura(form.facturarAId), lineas: activo ? lineasPorCalcular(form.lineas, suIva) : [], articulos: form.lineas.map((l) => l.productoId), fecha: form.fecha, moneda });

  const poner = (cambio: Partial<FormularioPresupuesto>) => setForm((f) => ({ ...f, ...cambio }));
  const [setLineas] = useState(() => (cambio: SetStateAction<LineaEnAlbaran[]>) => setForm((f) => ({ ...f, lineas: typeof cambio === "function" ? cambio(f.lineas) : cambio })));

  const cambiarPagador = useCambioDePagador({ form, poner, setLineas, cargos, cliente, actual: pagador, tiposIva, impuestos });
  const cambiarDivisa = useCambioDeDivisa({ form, poner, setLineas, cargos, moneda, fecha: form.fecha, guardada: suyo });

  /** Lo propuesto se pone donde seguía lo que se proponía antes. En uno guardado, nada hasta que se cambia de cliente. */
  const seAplica = useRef(!suyo);
  const anterior = useRef(SIN_PROPUESTA_PRESUPUESTO);
  useMonedaQueToca({ form, documentos: SIN_DOCUMENTOS, delPagador: seAplica.current && !copia ? pagador.divisa : null, poner, cambiarDivisa });
  const propuesta = useMemo(() => (para ? propuestaDePresupuesto(para, direcciones?.[0] ?? "") : SIN_PROPUESTA_PRESUPUESTO), [para, direcciones]);
  useEffect(() => {
    const antes = anterior.current;
    anterior.current = propuesta;
    if (seAplica.current) setForm((f) => conPropuestaDePresupuesto(f, antes, propuesta));
  }, [propuesta]);

  /** Con el cliente llegan lo habitual en él, los días que valen los presupuestos y los que tiene sin contestar. */
  const empezar = useCallback(async (c: Cliente) => {
    setError("");
    try {
      const suya = await leerPara(c.id);
      setPara(suya);
      setCliente(c);
      setEligiendo(false);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se ha podido abrir el presupuesto.");
    }
  }, []);
  /** Los artículos se quedan, con los precios del otro cliente. */
  function otroCliente() {
    seAplica.current = true;
    setEligiendo(true);
    setCliente(null);
    setPara(null);
    setForm((f) => ({ ...f, atencionDe: "", lineas: lineasParaOtroCliente(f.lineas) }));
  }

  /** Lo que se manda al guardar; se queja de lo que falta. */
  function cuerpo() {
    if (!cliente) throw new ErrorFicha("Selecciona el cliente.", "presupuesto");
    const falta = faltaEnPresupuesto(form.lineas);
    if (falta) throw new ErrorFicha(falta, "presupuesto");
    return { ...cuerpoPresupuesto(cliente.id, form, suIva), ...cargos.cuerpo() };
  }

  return { suyo, cliente, setCliente, para, setPara, form, setForm, poner, setLineas, eligiendo, error, setError, maestros, impuestos, pagador, cambiarPagador, moneda, cambiarDivisa, direcciones, personas, suIva, cargos, empezar, otroCliente, cuerpo };
}
export type EdicionDePresupuesto = ReturnType<typeof useEdicionPresupuesto>;

/** Las pestañas en las que se escribe: lo que se ofrece, el envío y las notas. */
export function pestanasEditables(e: EdicionDePresupuesto, { aviso, suAlmacen, serie }: {
  /** Con qué serie se numera uno nuevo. */
  serie?: ReactNode;
  /** Lo que hay que saber antes de cambiarlo. */
  aviso?: string;
  suAlmacen?: string;
}): Record<"presupuesto" | "envio" | "notas", Pestana> {
  const { cliente, form, poner, maestros, pagador } = e;
  const otros = e.para?.abiertos.filter((p) => p.id !== e.suyo?.id) ?? [];
  return {
    presupuesto: {
      id: "presupuesto", titulo: "Presupuesto",
      contenido: (
        <>
          {e.error && <p className="aviso error" role="alert">{e.error}</p>}
          {e.eligiendo ? (
            <div className="rejilla"><Campo etiqueta="Cliente" id="pr_cliente" ancho={4}><BuscadorCliente id="pr_cliente" autoFocus onElegir={(c) => void e.empezar(c)} /></Campo></div>
          ) : cliente && <ClienteDocumento cliente={cliente} onOtroCliente={e.otroCliente} pagador={pagador} onPagador={e.cambiarPagador} />}
          {cliente && (
            <>
              <EnCurso uno="Existe un presupuesto sin contestar" varios="presupuestos sin contestar" ruta="/presupuestos" documentos={otros}
                detalle={(p) => `: ${eur(p.base)}, ${situacionPresupuesto(p).nombre.toLowerCase()}`} />
              <CamposPresupuesto form={form} poner={poner} maestros={maestros} formaPagoCliente={pagador.formaPago} personas={e.personas} suAlmacen={suAlmacen} serie={serie} divisa={{ moneda: e.moneda, cambiar: e.cambiarDivisa }} />
              <h3 className="seccion-ficha">Líneas</h3>
              {aviso && <p className="aviso" role="note">{aviso}</p>}
              <LineasVenta documento="presupuesto" lineas={form.lineas} onCambio={e.setLineas} clienteId={cliente.id} facturarAId={aQuienSeFactura(form.facturarAId)} fecha={form.fecha} almacenId={form.almacenId} impuestos={e.impuestos} ivaRegimen={pagador.ivaRegimen}
                conRecargo={pagador.conRecargo} cargos={e.cargos} />
            </>
          )}
        </>
      ),
    },
    envio: { id: "envio", titulo: "Envío", contenido: <CamposEnvio form={form} poner={poner} maestros={maestros} direcciones={e.direcciones ?? []} /> },
    notas: { id: "notas", titulo: "Notas", contenido: <CamposNotas form={form} poner={poner} salen="en el presupuesto y sus documentos posteriores" /> },
  };
}
