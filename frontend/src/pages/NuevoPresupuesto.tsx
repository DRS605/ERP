import { useEffect, useState } from "react";
import { pestanasEditables, useEdicionPresupuesto } from "../components/EdicionPresupuesto";
import { useCampoSerie } from "../components/SelectorSerie";
import { Ficha } from "../components/Ficha";
import { api } from "../lib/cliente";
import { hoyIso, masDias } from "../lib/hoy";
import { ContextoMoneda } from "../lib/moneda";
import { copiaDeCargos, copiaDeLineas } from "../lib/pedidosVenta";
import { formularioDePresupuesto, formularioPresupuestoVacio, type Presupuesto } from "../lib/presupuestos";
import type { Cliente } from "../lib/tipos";

interface Props {
  /** Con qué se abre: ?cliente= o ?copia= con el presupuesto que se copia. */
  consulta: URLSearchParams;
  onHecho: (presupuesto: Presupuesto, enviar: boolean) => void;
  onCerrar: () => void;
}

/** Un presupuesto nuevo: con el cliente llega lo habitual en él y se añade lo que se le ofrece. Se guarda como borrador, o se guarda y se le manda. */
export function NuevoPresupuesto({ consulta, onHecho, onCerrar }: Props) {
  const edicion = useEdicionPresupuesto(true, formularioPresupuestoVacio, undefined, { copia: !!consulta.get("copia") });
  const { cliente, para, form, poner, empezar, setError, cargos } = edicion;
  const numeracion = useCampoSerie("pr_serie", "Presupuesto", { terceroId: cliente?.id, centroId: form.centroCosteId });
  const [copiado, setCopiado] = useState<Presupuesto | null>(null);

  // Vale los días de siempre, si no se dice otra cosa.
  useEffect(() => {
    if (para && !form.validez) poner({ validez: masDias(form.fecha || hoyIso(), para.diasValidez) });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [para]);

  useEffect(() => {
    const [suCliente, copia] = [consulta.get("cliente"), consulta.get("copia")];
    if (!suCliente && !copia) return;
    const original = copia ? api.get<Presupuesto>(`/presupuestos/${copia}`) : Promise.resolve(null);
    original.then(async (p) => {
      await empezar(await api.get<Cliente>(`/clientes/${p?.clienteId ?? suCliente}`));
      if (!p) return;
      const { atencionDe, plazoEntrega, almacenId, centroCosteId, formaPagoId, facturarAId, divisa, notasInternas } = formularioDePresupuesto(p);
      setCopiado(p);
      cargos.empezar(p.clienteId, copiaDeCargos(p));
      poner({ atencionDe, plazoEntrega, almacenId, centroCosteId, formaPagoId, facturarAId, divisa, notasInternas, lineas: copiaDeLineas(p) });
    }).catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const guardar = async (enviar: boolean) => onHecho(await api.post<Presupuesto>("/presupuestos", { ...edicion.cuerpo(), serie: numeracion.serie }), enviar);
  const { presupuesto, envio, notas } = pestanasEditables(edicion, { serie: numeracion.campo, aviso: copiado ? `Copia del ${copiado.numeroCompleto}, con precios actuales.` : undefined });
  return (
    <ContextoMoneda.Provider value={edicion.moneda}>
      <Ficha titulo="Nuevo presupuesto" sigueAbierta onCerrar={onCerrar} onGuardar={() => guardar(false)} principal={{ texto: "Guardar y enviar", onHacer: () => guardar(true) }}
        subtitulo={cliente && <span>{cliente.nombre}</span>} pestanas={[presupuesto, envio, notas]} />
    </ContextoMoneda.Provider>
  );
}
