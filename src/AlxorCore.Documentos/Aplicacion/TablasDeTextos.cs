namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Los textos de los documentos en cada idioma: español, inglés, francés, alemán, italiano y portugués.</summary>
internal static class TablasDeTextos
{
    public const string Impresos = """
        Factura | Invoice | Facture | Rechnung | Fattura | Fatura
        Factura rectificativa | Corrective invoice | Facture rectificative | Rechnungskorrektur | Fattura rettificativa | Fatura retificativa
        Factura simplificada | Simplified invoice | Facture simplifiée | Kleinbetragsrechnung | Fattura semplificata | Fatura simplificada
        Presupuesto | Quotation | Devis | Angebot | Preventivo | Orçamento
        Pedido | Order | Commande | Auftrag | Ordine | Encomenda
        Pedidos | Orders | Commandes | Aufträge | Ordini | Encomendas
        Pedido de compra | Purchase order | Bon de commande | Bestellung | Ordine di acquisto | Nota de encomenda
        Albarán de compra | Goods received note | Bon de réception | Wareneingangsschein | Bolla di entrata | Nota de receção
        Albarán | Delivery note | Bon de livraison | Lieferschein | Bolla di consegna | Nota de entrega
        Albaranes | Delivery notes | Bons de livraison | Lieferscheine | Bolle di consegna | Notas de entrega
        Facturas | Invoices | Factures | Rechnungen | Fatture | Faturas
        Devolución | Goods return note | Bon de retour | Warenrücksendung | Bolla di reso | Nota de devolução
        Anulada | Cancelled | Annulée | Storniert | Annullata | Anulada
        Anulado | Cancelled | Annulé | Storniert | Annullato | Anulado
        Cancelado | Cancelled | Annulée | Storniert | Annullato | Cancelada
        Sustituido | Superseded | Remplacé | Ersetzt | Sostituito | Substituído
        Borrador, sin confirmar | Draft, not confirmed | Brouillon, non confirmé | Entwurf, nicht bestätigt | Bozza, non confermato | Rascunho, por confirmar
        Válido hasta el {0} | Valid until {0} | Valable jusqu'au {0} | Gültig bis {0} | Valido fino al {0} | Válido até {0}
        Cliente | Customer | Client | Kunde | Cliente | Cliente
        Proveedor | Supplier | Fournisseur | Lieferant | Fornitore | Fornecedor
        Entregar en | Deliver to | Livrer à | Lieferadresse | Consegnare a | Entregar em
        Entregar en: {0} | Deliver to: {0} | Livrer à : {0} | Lieferadresse: {0} | Consegnare a: {0} | Entregar em: {0}
        Entregar el {0} | Deliver on {0} | Livrer le {0} | Lieferung am {0} | Consegnare il {0} | Entregar em {0}
        Comprador | Buyer | Acheteur | Einkäufer | Referente acquisti | Comprador
        Fecha de entrega | Delivery date | Date de livraison | Liefertermin | Data di consegna | Data de entrega
        Pendiente de aprobación | Pending approval | En attente d'approbation | Genehmigung ausstehend | In attesa di approvazione | Pendente de aprovação
        Petición de oferta | Request for quotation | Demande de prix | Angebotsanfrage | Richiesta di offerta | Pedido de cotação
        Petición de oferta {0} | Request for quotation {0} | Demande de prix {0} | Angebotsanfrage {0} | Richiesta di offerta {0} | Pedido de cotação {0}
        Asunto | Subject | Objet | Betreff | Oggetto | Assunto
        Respuesta antes del | Reply by | Réponse avant le | Antwort bis | Risposta entro il | Resposta até
        Validez de la oferta | Quotation valid until | Validité de l'offre | Gültigkeit des Angebots | Validità dell'offerta | Validade da proposta
        Fecha, firma y sello del proveedor | Supplier's date, signature and stamp | Date, signature et cachet du fournisseur | Datum, Unterschrift und Stempel des Lieferanten | Data, firma e timbro del fornitore | Data, assinatura e carimbo do fornecedor
        Rogamos indiquen los precios sin impuestos y el número de esta petición en su oferta. Este documento no constituye un pedido. | Please quote prices excluding tax and state the number of this request in your quotation. This document is not a purchase order. | Merci d'indiquer les prix hors taxes et le numéro de cette demande dans votre offre. Ce document ne constitue pas une commande. | Bitte geben Sie in Ihrem Angebot die Preise ohne Steuern und die Nummer dieser Anfrage an. Dieses Dokument ist keine Bestellung. | Si prega di indicare nell'offerta i prezzi al netto delle imposte e il numero di questa richiesta. Il presente documento non costituisce un ordine. | Agradecemos que indiquem na proposta os preços sem impostos e o número deste pedido. Este documento não constitui uma encomenda.
        Sustituye a la enviada el {0} | Replaces the one sent on {0} | Remplace celle envoyée le {0} | Ersetzt die Anfrage vom {0} | Sostituisce quella inviata il {0} | Substitui o enviado em {0}
        Adjuntamos nuestra petición de oferta. | Please find attached our request for quotation. | Veuillez trouver ci-joint notre demande de prix. | Anbei erhalten Sie unsere Angebotsanfrage. | In allegato la nostra richiesta di offerta. | Segue em anexo o nosso pedido de cotação.
        Adjuntamos nuestra petición de oferta modificada, que sustituye a la enviada el {0}. | Please find attached our amended request for quotation, which replaces the one sent on {0}. | Veuillez trouver ci-joint notre demande de prix modifiée, qui remplace celle envoyée le {0}. | Anbei erhalten Sie unsere geänderte Angebotsanfrage, die die Anfrage vom {0} ersetzt. | In allegato la nostra richiesta di offerta modificata, che sostituisce quella inviata il {0}. | Segue em anexo o nosso pedido de cotação alterado, que substitui o enviado em {0}.
        Rogamos nos remitan su oferta. | Please send us your quotation. | Merci de nous adresser votre offre. | Wir bitten um Ihr Angebot. | Restiamo in attesa della vostra offerta. | Agradecemos o envio da vossa proposta.
        Rogamos nos remitan su oferta antes del {0}. | Please send us your quotation by {0}. | Merci de nous adresser votre offre avant le {0}. | Wir bitten um Ihr Angebot bis zum {0}. | Restiamo in attesa della vostra offerta entro il {0}. | Agradecemos o envio da vossa proposta até {0}.
        Sustituye al enviado el {0} | Replaces the one sent on {0} | Remplace celui envoyé le {0} | Ersetzt die Bestellung vom {0} | Sostituisce quello inviato il {0} | Substitui a enviada em {0}
        Se factura a | Invoice to | Facturé à | Rechnung an | Fatturare a | Faturar a
        Se envía a | Ship to | Livré à | Lieferung an | Spedire a | Enviar para
        Entregado a | Delivered to | Livré à | Geliefert an | Consegnato a | Entregue a
        Entregado a {0} | Delivered to {0} | Livré à {0} | Geliefert an {0} | Consegnato a {0} | Entregue a {0}
        NIF | Tax ID | N° fiscal | Steuer-Nr. | Cod. fiscale | NIF
        NIF-IVA | VAT no. | N° TVA | USt-IdNr. | P. IVA | N.º IVA
        Fecha de la operación | Date of supply | Date de l'opération | Leistungsdatum | Data dell'operazione | Data da operação
        Periodo facturado | Billing period | Période facturée | Abrechnungszeitraum | Periodo fatturato | Período faturado
        Vencimiento | Due date | Échéance | Fällig am | Scadenza | Vencimento
        Vencimientos | Due dates | Échéances | Fälligkeiten | Scadenze | Vencimentos
        Forma de pago | Payment terms | Conditions de paiement | Zahlungsbedingungen | Condizioni di pagamento | Condições de pagamento
        Pronto pago | Early payment discount | Escompte pour paiement anticipé | Skonto | Sconto per pagamento anticipato | Desconto de pronto pagamento
        Referencia | Reference | Référence | Referenz | Riferimento | Referência
        Su referencia | Your reference | Votre référence | Ihre Referenz | Vostro riferimento | Vossa referência
        Su ref.: {0} | Your ref.: {0} | Votre réf. : {0} | Ihre Ref.: {0} | Vs. rif.: {0} | V. ref.: {0}
        Comercial | Sales contact | Contact commercial | Ansprechpartner | Referente commerciale | Comercial
        Almacén | Warehouse | Entrepôt | Lager | Magazzino | Armazém
        Almacén de salida | Dispatch warehouse | Entrepôt de départ | Versandlager | Magazzino di partenza | Armazém de saída
        Transportista | Carrier | Transporteur | Spediteur | Vettore | Transportadora
        Portes | Freight | Port | Fracht | Porto | Portes
        Pagados | Prepaid | Payé | Frei | Franco | Pagos
        Debidos | Collect | Dû | Unfrei | Assegnato | Devidos
        Incoterm | Incoterm | Incoterm | Incoterm | Incoterm | Incoterm
        Moneda | Currency | Devise | Währung | Valuta | Moeda
        A la atención de | Attention | À l'attention de | Zu Händen von | Alla cortese attenzione di | Ao cuidado de
        Plazo de entrega | Delivery time | Délai de livraison | Lieferzeit | Tempi di consegna | Prazo de entrega
        Entrega | Delivery | Livraison | Lieferung | Consegna | Entrega
        Pedido por | Ordered by | Commandé par | Bestellt von | Ordinato da | Pedido por
        Matrícula | Vehicle registration | Immatriculation | Kennzeichen | Targa | Matrícula
        Conductor | Driver | Conducteur | Fahrer | Conducente | Condutor
        Salida | Departure | Départ | Abfahrt | Partenza | Saída
        Llegada | Arrival | Arrivée | Ankunft | Arrivo | Chegada
        Bultos | Packages | Colis | Packstücke | Colli | Volumes
        Transporte | Transport | Transport | Transport | Trasporto | Transporte
        Contenedor | Container | Conteneur | Container | Container | Contentor
        Precinto | Seal | Scellé | Plombe | Sigillo | Selo
        Buque o vuelo | Vessel or flight | Navire ou vol | Schiff oder Flug | Nave o volo | Navio ou voo
        Conocimiento de embarque | Bill of lading | Connaissement | Konnossement | Polizza di carico | Conhecimento de embarque
        Lugar de carga | Place of loading | Lieu de chargement | Ladeort | Luogo di carico | Local de carga
        Lugar de descarga | Place of unloading | Lieu de déchargement | Entladeort | Luogo di scarico | Local de descarga
        País de expedición | Country of dispatch | Pays d'expédition | Versendungsland | Paese di spedizione | País de expedição
        País de origen: {0} | Country of origin: {0} | Pays d'origine : {0} | Ursprungsland: {0} | Paese di origine: {0} | País de origem: {0}
        Marítimo | Sea | Maritime | Seeverkehr | Marittimo | Marítimo
        Ferrocarril | Rail | Ferroviaire | Eisenbahn | Ferroviario | Ferroviário
        Carretera | Road | Routier | Straße | Stradale | Rodoviário
        Aéreo | Air | Aérien | Luftverkehr | Aereo | Aéreo
        Envío postal | Postal consignment | Envoi postal | Postsendung | Invio postale | Remessa postal
        Instalación de transporte fija | Fixed transport installation | Installation de transport fixe | Fest installierte Transporteinrichtung | Installazione di trasporto fissa | Instalação de transporte fixa
        Navegación interior | Inland waterway | Navigation intérieure | Binnenschifffahrt | Navigazione interna | Navegação interior
        Autopropulsión | Own propulsion | Propulsion propre | Eigener Antrieb | Propulsione propria | Propulsão própria
        Peso | Weight | Poids | Gewicht | Peso | Peso
        Descripción | Description | Désignation | Beschreibung | Descrizione | Descrição
        Cantidad | Quantity | Quantité | Menge | Quantità | Quantidade
        Precio | Price | Prix | Preis | Prezzo | Preço
        Dto. | Disc. | Remise | Rabatt | Sconto | Desc.
        IVA | VAT | TVA | USt. | IVA | IVA
        Impuestos | Taxes | Taxes | Steuern | Imposte | Impostos
        Base | Net amount | Montant HT | Netto | Imponibile | Valor líquido
        Tipo | Rate | Taux | Satz | Aliquota | Taxa
        Cuota | Tax | Taxe | Steuer | Imposta | Imposto
        Cuota {0} | {0} amount | Montant {0} | {0}-Betrag | Importo {0} | Valor do {0}
        % RE | % ES | % SE | % AZ | % SE | % RE
        Cuota RE | ES amount | Montant SE | AZ-Betrag | Importo SE | Valor do RE
        Base imponible | Taxable amount | Total HT | Nettobetrag | Imponibile | Base tributável
        Suplido: {0} | Disbursement: {0} | Débours : {0} | Auslage: {0} | Anticipazione: {0} | Despesa por conta do cliente: {0}
        Suplidos | Disbursements | Débours | Auslagen | Anticipazioni | Despesas por conta do cliente
        Recargo de equivalencia | Equivalence surcharge | Supplément d'équivalence | Ausgleichszuschlag | Sovrapprezzo di equivalenza | Recargo de equivalência
        Retención IRPF | Withholding tax (IRPF) | Retenue à la source (IRPF) | Quellensteuer (IRPF) | Ritenuta d'acconto (IRPF) | Retenção na fonte (IRPF)
        Retención IRPF ({0}) | Withholding tax (IRPF, {0}) | Retenue à la source (IRPF, {0}) | Quellensteuer (IRPF, {0}) | Ritenuta d'acconto (IRPF, {0}) | Retenção na fonte (IRPF, {0})
        Total | Total | Total TTC | Gesamtbetrag | Totale | Total
        Total sin IVA | Total excl. VAT | Total HT | Gesamt ohne USt. | Totale IVA esclusa | Total sem IVA
        Suma de las líneas | Sum of lines | Total des lignes | Summe der Positionen | Totale delle righe | Soma das linhas
        Contravalor en euros | Equivalent in euros | Contre-valeur en euros | Gegenwert in Euro | Controvalore in euro | Contravalor em euros
        Total en euros | Total in euros | Total en euros | Gesamtbetrag in Euro | Totale in euro | Total em euros
        Cambio | Exchange rate | Taux de change | Wechselkurs | Tasso di cambio | Taxa de câmbio
        Cambio acordado | Agreed exchange rate | Taux de change convenu | Vereinbarter Wechselkurs | Tasso di cambio concordato | Taxa de câmbio acordada
        {0} a {1} | {0} at {1} | {0} à {1} | {0} zu {1} | {0} a {1} | {0} a {1}
        {0} kg a {1} | {0} kg at {1} | {0} kg à {1} | {0} kg zu {1} | {0} kg a {1} | {0} kg a {1}
        {0} bulto a {1} | {0} package at {1} | {0} colis à {1} | {0} Packstück zu {1} | {0} collo a {1} | {0} volume a {1}
        {0} bultos a {1} | {0} packages at {1} | {0} colis à {1} | {0} Packstücke zu {1} | {0} colli a {1} | {0} volumes a {1}
        {0} palé a {1} | {0} pallet at {1} | {0} palette à {1} | {0} Palette zu {1} | {0} pallet a {1} | {0} palete a {1}
        {0} palés a {1} | {0} pallets at {1} | {0} palettes à {1} | {0} Paletten zu {1} | {0} pallet a {1} | {0} paletes a {1}
        Impuesto especial sobre los envases de plástico no reutilizables (kg de plástico no reciclado) | Spanish excise duty on non-reusable plastic packaging (kg of non-recycled plastic) | Taxe espagnole sur les emballages plastiques non réutilisables (kg de plastique non recyclé) | Spanische Sondersteuer auf nicht wiederverwendbare Kunststoffverpackungen (kg nicht recycelter Kunststoff) | Imposta speciale spagnola sugli imballaggi di plastica non riutilizzabili (kg di plastica non riciclata) | Imposto especial espanhol sobre as embalagens de plástico não reutilizáveis (kg de plástico não reciclado)
        Descuento por pronto pago ({0}) | Early payment discount ({0}) | Escompte pour paiement anticipé ({0}) | Skonto ({0}) | Sconto per pagamento anticipato ({0}) | Desconto de pronto pagamento ({0})
        (por kilo) | (per kilo) | (au kilo) | (pro Kilo) | (al chilo) | (por quilo)
        (por unidad) | (per unit) | (à l'unité) | (pro Stück) | (per unità) | (por unidade)
        (por bulto) | (per package) | (par colis) | (pro Packstück) | (per collo) | (por volume)
        (por palé) | (per pallet) | (par palette) | (pro Palette) | (per pallet) | (por palete)
        Ingresar en | Pay to | Virement à | Zahlung an | Versare su | Pagar para
        Observaciones | Notes | Observations | Bemerkungen | Note | Observações
        Por fijar | To be set | À fixer | Noch offen | Da definire | A definir
        Motivo | Reason | Motif | Grund | Motivo | Motivo
        Pendiente de recibir | Not yet received | Pas encore reçu | Noch nicht eingegangen | Non ancora ricevuto | Por receber
        Recibida el | Received on | Reçu le | Eingegangen am | Ricevuto il | Recebida em
        Abonada en | Credited on | Crédité sur | Gutgeschrieben mit | Accreditato con | Creditada em
        Motivo: {0} | Reason: {0} | Motif : {0} | Grund: {0} | Motivo: {0} | Motivo: {0}
        Motivo de la anulación: {0} | Reason for cancellation: {0} | Motif de l'annulation : {0} | Grund der Stornierung: {0} | Motivo dell'annullamento: {0} | Motivo da anulação: {0}
        Rectifica a una factura anterior | Corrects a previous invoice | Rectifie une facture antérieure | Berichtigt eine frühere Rechnung | Rettifica una fattura precedente | Retifica uma fatura anterior
        Rectifica a la factura {0} | Corrects invoice {0} | Rectifie la facture {0} | Berichtigt die Rechnung {0} | Rettifica la fattura {0} | Retifica a fatura {0}
        Rectifica a la factura {0} de {1} | Corrects invoice {0} of {1} | Rectifie la facture {0} du {1} | Berichtigt die Rechnung {0} vom {1} | Rettifica la fattura {0} del {1} | Retifica a fatura {0} de {1}
        Importe de la rectificación: {0} | Amount of the correction: {0} | Montant de la rectification : {0} | Betrag der Berichtigung: {0} | Importo della rettifica: {0} | Valor da retificação: {0}
        Devolución de mercancía | Goods returned | Retour de marchandise | Warenrückgabe | Reso di merce | Devolução de mercadoria
        Devolución de envases | Packaging returned | Retour d'emballages | Rückgabe von Leergut | Reso di imballaggi | Devolução de embalagens
        Descuento posterior a la venta | Discount granted after the sale | Remise accordée après la vente | Nachträglicher Rabatt | Sconto successivo alla vendita | Desconto posterior à venda
        Cambio de precio acordado después de la venta | Price change agreed after the sale | Modification de prix convenue après la vente | Nach dem Verkauf vereinbarte Preisänderung | Variazione di prezzo concordata dopo la vendita | Alteração de preço acordada após a venda
        La venta queda sin efecto | The sale is cancelled | La vente est annulée | Der Verkauf wird rückgängig gemacht | La vendita è annullata | A venda fica sem efeito
        Tipo o régimen de IVA mal aplicado | Wrong VAT rate or scheme applied | Taux ou régime de TVA mal appliqué | Falscher Steuersatz oder falsche Steuerregelung | Aliquota o regime IVA errati | Taxa ou regime de IVA mal aplicados
        Datos del cliente equivocados | Wrong customer details | Coordonnées du client erronées | Falsche Kundendaten | Dati del cliente errati | Dados do cliente errados
        Cantidad, precio o descuento equivocados | Wrong quantity, price or discount | Quantité, prix ou remise erronés | Falsche Menge, falscher Preis oder Rabatt | Quantità, prezzo o sconto errati | Quantidade, preço ou desconto errados
        Rectificación por sustitución: estos importes sustituyen a los de la factura rectificada. | Correction by replacement: these amounts replace those of the corrected invoice. | Rectification par substitution : ces montants remplacent ceux de la facture rectifiée. | Berichtigung durch Ersetzung: Diese Beträge ersetzen die der berichtigten Rechnung. | Rettifica per sostituzione: questi importi sostituiscono quelli della fattura rettificata. | Retificação por substituição: estes valores substituem os da fatura retificada.
        Rectificación por diferencias: estos importes se suman a los de la factura rectificada, que sigue vigente. | Correction by difference: these amounts are added to those of the corrected invoice, which remains valid. | Rectification par différence : ces montants s'ajoutent à ceux de la facture rectifiée, qui reste valable. | Berichtigung durch Differenz: Diese Beträge kommen zu denen der berichtigten Rechnung hinzu, die weiterhin gültig ist. | Rettifica per differenza: questi importi si sommano a quelli della fattura rettificata, che resta valida. | Retificação por diferenças: estes valores somam-se aos da fatura retificada, que continua válida.
        Rectificación por diferencias: estos importes se suman a los de las facturas rectificadas, que siguen vigentes. | Correction by difference: these amounts are added to those of the corrected invoices, which remain valid. | Rectification par différence : ces montants s'ajoutent à ceux des factures rectifiées, qui restent valables. | Berichtigung durch Differenz: Diese Beträge kommen zu denen der berichtigten Rechnungen hinzu, die weiterhin gültig sind. | Rettifica per differenza: questi importi si sommano a quelli delle fatture rettificate, che restano valide. | Retificação por diferenças: estes valores somam-se aos das faturas retificadas, que continuam válidas.
        Cliente en concurso de acreedores (artículo 80.Tres de la Ley del IVA) | Customer in insolvency proceedings (article 80.Three of the Spanish VAT Act) | Client en procédure collective (article 80.Trois de la loi espagnole sur la TVA) | Kunde im Insolvenzverfahren (Artikel 80.Drei des spanischen Mehrwertsteuergesetzes) | Cliente in procedura concorsuale (articolo 80.Tre della legge spagnola sull'IVA) | Cliente em processo de insolvência (artigo 80.Três da Lei do IVA espanhola)
        Crédito incobrable (artículo 80.Cuatro de la Ley del IVA) | Bad debt (article 80.Four of the Spanish VAT Act) | Créance irrécouvrable (article 80.Quatre de la loi espagnole sur la TVA) | Uneinbringliche Forderung (Artikel 80.Vier des spanischen Mehrwertsteuergesetzes) | Credito inesigibile (articolo 80.Quattro della legge spagnola sull'IVA) | Crédito incobrável (artigo 80.Quatro da Lei do IVA espanhola)
        El importe pendiente se reduce solo en el impuesto: {0} | The amount you owe is reduced only by the tax: {0} | Le montant que vous devez ne diminue que de la taxe : {0} | Ihre Schuld verringert sich nur um die Steuer: {0} | L'importo dovuto diminuisce solo dell'imposta: {0} | O valor em dívida diminui apenas no imposto: {0}
        A pagar con esta factura: {0} | Payable with this invoice: {0} | À payer avec cette facture : {0} | Mit dieser Rechnung zu zahlen: {0} | Da pagare con questa fattura: {0} | A pagar com esta fatura: {0}
        La base imponible y el impuesto de la factura rectificada se modifican solo a efectos fiscales: el importe sin impuestos sigue pendiente de pago íntegramente. | The taxable amount and tax of the corrected invoice change only for the tax authorities: the full amount excluding tax remains due. | La base d'imposition et la taxe de la facture rectifiée ne sont modifiées que vis-à-vis du fisc : le montant hors taxe reste dû en totalité. | Bemessungsgrundlage und Steuer der berichtigten Rechnung ändern sich nur gegenüber der Finanzverwaltung: Der Nettobetrag bleibt in voller Höhe geschuldet. | La base imponibile e l'imposta della fattura rettificata cambiano solo nei confronti del fisco: l'importo al netto dell'imposta resta interamente dovuto. | A base tributável e o imposto da fatura retificada só mudam perante as Finanças: o valor sem imposto continua a ser devido na totalidade.
        Se vuelve a repercutir el impuesto que se había recuperado. El importe sin impuestos ya se debía en la factura rectificada. | The tax previously recovered is charged again. The amount excluding tax was already due under the corrected invoice. | La taxe qui avait été récupérée est de nouveau facturée. Le montant hors taxe était déjà dû au titre de la facture rectifiée. | Die zuvor zurückgeholte Steuer wird erneut in Rechnung gestellt. Der Nettobetrag war bereits aus der berichtigten Rechnung geschuldet. | L'imposta precedentemente recuperata viene nuovamente addebitata. L'importo al netto dell'imposta era già dovuto con la fattura rettificata. | O imposto que tinha sido recuperado volta a ser cobrado. O valor sem imposto já era devido na fatura retificada.
        Emitida en sustitución de la factura simplificada {0} | Issued in place of simplified invoice {0} | Émise en remplacement de la facture simplifiée {0} | Ausgestellt anstelle der Kleinbetragsrechnung {0} | Emessa in sostituzione della fattura semplificata {0} | Emitida em substituição da fatura simplificada {0}
        Emitida en sustitución de las facturas simplificadas {0} | Issued in place of simplified invoices {0} | Émise en remplacement des factures simplifiées {0} | Ausgestellt anstelle der Kleinbetragsrechnungen {0} | Emessa in sostituzione delle fatture semplificate {0} | Emitida em substituição das faturas simplificadas {0}
        Factura simplificada {0} del {1} | Simplified invoice {0} of {1} | Facture simplifiée {0} du {1} | Kleinbetragsrechnung {0} vom {1} | Fattura semplificata {0} del {1} | Fatura simplificada {0} de {1}
        Rectificativa {0} del {1} | Correction invoice {0} of {1} | Facture rectificative {0} du {1} | Berichtigungsrechnung {0} vom {1} | Fattura rettificativa {0} del {1} | Fatura retificativa {0} de {1}
        Rectifica a las facturas: | Corrects invoices: | Rectifie les factures : | Berichtigt die Rechnungen: | Rettifica le fatture: | Retifica as faturas:
        Factura {0} de {1}: {2} | Invoice {0} of {1}: {2} | Facture {0} du {1} : {2} | Rechnung {0} vom {1}: {2} | Fattura {0} del {1}: {2} | Fatura {0} de {1}: {2}
        Albarán {0} | Delivery note {0} | Bon de livraison {0} | Lieferschein {0} | Bolla di consegna {0} | Nota de entrega {0}
        Albarán {0} del {1} | Delivery note {0} of {1} | Bon de livraison {0} du {1} | Lieferschein {0} vom {1} | Bolla di consegna {0} del {1} | Nota de entrega {0} de {1}
        Reclamación | Complaint | Réclamation | Reklamation | Reclamo | Reclamação
        Reclamación {0} | Complaint {0} | Réclamation {0} | Reklamation {0} | Reclamo {0} | Reclamação {0}
        Respuesta a la reclamación {0} | Reply to complaint {0} | Réponse à la réclamation {0} | Antwort auf die Reklamation {0} | Risposta al reclamo {0} | Resposta à reclamação {0}
        Descripción de la reclamación | What you reported | Ce que vous nous avez signalé | Ihre Beanstandung | Quanto ci ha segnalato | O que nos indicou
        Nuestra respuesta | Our reply | Notre réponse | Unsere Antwort | La nostra risposta | A nossa resposta
        Resultado | Outcome | Décision | Entscheidung | Esito | Resultado
        Aceptada | Accepted | Acceptée | Anerkannt | Accolto | Aceite
        Aceptada en parte | Partly accepted | Acceptée en partie | Teilweise anerkannt | Accolto in parte | Aceite em parte
        No aceptada | Not accepted | Non acceptée | Nicht anerkannt | Non accolto | Não aceite
        Fecha de la respuesta | Date of reply | Date de la réponse | Datum der Antwort | Data della risposta | Data da resposta
        Reclamado | Claimed | Réclamé | Beanstandet | Reclamato | Reclamado
        Compensación | Compensation | Compensation | Ausgleich | Compensazione | Compensação
        Abono de {0} | Credit of {0} | Avoir de {0} | Gutschrift über {0} | Accredito di {0} | Crédito de {0}
        Reposición de {0} | Replacement of {0} | Remplacement de {0} | Ersatzlieferung von {0} | Sostituzione di {0} | Reposição de {0}
        Devolución de {0} | Return of {0} | Retour de {0} | Rückgabe von {0} | Reso di {0} | Devolução de {0}
        Se descuentan {0} | Deduction of {0} | Déduction de {0} | Abzug von {0} | Detrazione di {0} | Dedução de {0}
        Sin compensación | No compensation | Sans compensation | Kein Ausgleich | Nessuna compensazione | Sem compensação
        Compensada con | Settled with | Compensée par | Ausgeglichen mit | Compensato con | Compensada com
        Fotos | Photos | Photos | Fotos | Foto | Fotografias
        Hemos recibido su reclamación y la estamos estudiando. | We have received your complaint and are looking into it. | Nous avons bien reçu votre réclamation et nous l'étudions. | Wir haben Ihre Reklamation erhalten und prüfen sie. | Abbiamo ricevuto il suo reclamo e lo stiamo esaminando. | Recebemos a sua reclamação e estamos a analisá-la.
        Hemos recibido su reclamación y la estamos estudiando. Le contestaremos antes del {0}. | We have received your complaint and are looking into it. We will reply by {0}. | Nous avons bien reçu votre réclamation et nous l'étudions. Nous vous répondrons avant le {0}. | Wir haben Ihre Reklamation erhalten und prüfen sie. Sie erhalten bis zum {0} eine Antwort. | Abbiamo ricevuto il suo reclamo e lo stiamo esaminando. Le risponderemo entro il {0}. | Recebemos a sua reclamação e estamos a analisá-la. Responderemos até {0}.
        Los importes no incluyen impuestos. | Amounts exclude taxes. | Montants hors taxes. | Beträge ohne Steuern. | Importi al netto delle imposte. | Valores sem impostos.
        Adjuntamos la respuesta a su reclamación. | Please find attached our reply to your complaint. | Veuillez trouver ci-joint la réponse à votre réclamation. | Anbei erhalten Sie unsere Antwort auf Ihre Reklamation. | In allegato trova la risposta al suo reclamo. | Segue em anexo a resposta à sua reclamação.
        Hemos recibido su reclamación. Adjuntamos un resumen. | We have received your complaint. Please find attached a summary of what you reported. | Nous avons bien reçu votre réclamation. Veuillez trouver ci-joint un résumé de ce que vous nous avez signalé. | Wir haben Ihre Reklamation erhalten. Anbei erhalten Sie eine Zusammenfassung Ihrer Beanstandung. | Abbiamo ricevuto il suo reclamo. In allegato trova un riepilogo di quanto ci ha segnalato. | Recebemos a sua reclamação. Segue em anexo um resumo do que nos indicou.
        Reclamación {0} del {1} | Complaint {0} of {1} | Réclamation {0} du {1} | Reklamation {0} vom {1} | Reclamo {0} del {1} | Reclamação {0} de {1}
        Devolución {0} | Goods return note {0} | Bon de retour {0} | Warenrücksendung {0} | Bolla di reso {0} | Nota de devolução {0}
        Pedido {0} | Order {0} | Commande {0} | Auftrag {0} | Ordine {0} | Encomenda {0}
        Presupuesto {0} | Quotation {0} | Devis {0} | Angebot {0} | Preventivo {0} | Orçamento {0}
        Factura {0} | Invoice {0} | Facture {0} | Rechnung {0} | Fattura {0} | Fatura {0}
        Factura {0} del {1} | Invoice {0} of {1} | Facture {0} du {1} | Rechnung {0} vom {1} | Fattura {0} del {1} | Fatura {0} de {1}
        Lote {0} | Batch {0} | Lot {0} | Charge {0} | Lotto {0} | Lote {0}
        Lote {0}: {1} | Batch {0}: {1} | Lot {0} : {1} | Charge {0}: {1} | Lotto {0}: {1} | Lote {0}: {1}
        Albarán de compra {0} | Goods received note {0} | Bon de réception {0} | Wareneingangsschein {0} | Bolla di entrata {0} | Nota de receção {0}
        Almacén: {0} | Warehouse: {0} | Entrepôt : {0} | Lager: {0} | Magazzino: {0} | Armazém: {0}
        Albarán del proveedor | Supplier delivery note | Bon de livraison du fournisseur | Lieferschein des Lieferanten | Bolla del fornitore | Guia do fornecedor
        Lote {0}: {1}. Caducidad: {2} | Batch {0}: {1}. Expiry date: {2} | Lot {0} : {1}. Péremption : {2} | Charge {0}: {1}. Verfallsdatum: {2} | Lotto {0}: {1}. Scadenza: {2} | Lote {0}: {1}. Validade: {2}
        Documento interno de recepción de mercancía. | Internal goods receipt document. | Document interne de réception de marchandises. | Interner Wareneingangsbeleg. | Documento interno di ricevimento merci. | Documento interno de receção de mercadorias.
        Recibido por (nombre y firma) | Received by (name and signature) | Reçu par (nom et signature) | Empfangen von (Name und Unterschrift) | Ricevuto da (nome e firma) | Recebido por (nome e assinatura)
        Devolución a proveedor | Return to supplier | Retour au fournisseur | Rücksendung an den Lieferanten | Reso a fornitore | Devolução a fornecedor
        Devolución a proveedor {0} | Return to supplier {0} | Retour au fournisseur {0} | Rücksendung an den Lieferanten {0} | Reso a fornitore {0} | Devolução a fornecedor {0}
        Devuelto al proveedor | Returned to the supplier | Retourné au fournisseur | An den Lieferanten zurückgesandt | Reso al fornitore | Devolvido ao fornecedor
        Cantidad devuelta: {0} | Quantity returned: {0} | Quantité retournée : {0} | Zurückgesandte Menge: {0} | Quantità resa: {0} | Quantidade devolvida: {0}
        Pendiente de salida | Not yet dispatched | Pas encore expédié | Noch nicht versandt | Non ancora spedito | Pendente de saída
        Autorización | Authorisation | Autorisation | Freigabe | Autorizzazione | Autorização
        Fecha de salida | Dispatch date | Date d'expédition | Versanddatum | Data di spedizione | Data de saída
        Motivo de la anulación | Reason for cancellation | Motif de l'annulation | Grund der Stornierung | Motivo dell'annullamento | Motivo da anulação
        Abono | Credit note | Avoir | Gutschrift | Nota di credito | Nota de crédito
        Reposición | Replacement | Remplacement | Ersatzlieferung | Sostituzione | Substituição
        Mercancía defectuosa | Defective goods | Marchandise défectueuse | Mangelhafte Ware | Merce difettosa | Mercadoria defeituosa
        Calidad no conforme | Quality not as agreed | Qualité non conforme | Qualität nicht vereinbarungsgemäß | Qualità non conforme | Qualidade não conforme
        Mercancía deteriorada en el transporte | Goods damaged in transit | Marchandise endommagée pendant le transport | Transportschaden | Merce danneggiata durante il trasporto | Mercadoria danificada no transporte
        Mercancía caducada o próxima a caducar | Goods expired or close to expiry | Marchandise périmée ou proche de la péremption | Ware abgelaufen oder kurz vor Ablauf | Merce scaduta o prossima alla scadenza | Mercadoria caducada ou próxima da caducidade
        Artículo distinto del pedido | Item other than ordered | Article différent de celui commandé | Anderer Artikel als bestellt | Articolo diverso da quello ordinato | Artigo diferente do encomendado
        Cantidad superior a la pedida | Quantity over the order | Quantité supérieure à la commande | Mehrlieferung gegenüber der Bestellung | Quantità superiore all'ordine | Quantidade superior à encomendada
        Entrega fuera de plazo | Late delivery | Livraison hors délai | Verspätete Lieferung | Consegna in ritardo | Entrega fora de prazo
        Retirada solicitada por el proveedor | Recall requested by the supplier | Rappel demandé par le fournisseur | Rückruf durch den Lieferanten | Ritiro richiesto dal fornitore | Recolha solicitada pelo fornecedor
        Devolución acordada | Return as agreed | Retour convenu | Vereinbarte Rücksendung | Reso concordato | Devolução acordada
        Otra causa | Other reason | Autre motif | Sonstiger Grund | Altro motivo | Outro motivo
        Rogamos nos remitan la factura rectificativa correspondiente, con el número de esta devolución. | Please send us the corresponding credit note, quoting the number of this return. | Merci de nous adresser l'avoir correspondant en mentionnant le numéro de ce retour. | Bitte senden Sie uns die entsprechende Gutschrift unter Angabe der Nummer dieser Rücksendung. | Vi preghiamo di inviarci la relativa nota di credito, indicando il numero di questo reso. | Agradecemos o envio da nota de crédito correspondente, com o número desta devolução.
        Rogamos la reposición de la mercancía devuelta, con el número de esta devolución en su albarán. | Please replace the returned goods, quoting the number of this return on your delivery note. | Merci de remplacer la marchandise retournée en mentionnant le numéro de ce retour sur votre bon de livraison. | Bitte ersetzen Sie die zurückgesandte Ware und geben Sie die Nummer dieser Rücksendung auf Ihrem Lieferschein an. | Vi preghiamo di sostituire la merce resa, indicando il numero di questo reso sulla vostra bolla di consegna. | Agradecemos a substituição da mercadoria devolvida, com o número desta devolução na vossa nota de entrega.
        Adjuntamos el documento de nuestra devolución de mercancía. Rogamos nos remitan la factura rectificativa correspondiente. | Please find attached the document for the goods we are returning. Please send us the corresponding credit note. | Veuillez trouver ci-joint le document de notre retour de marchandise. Merci de nous adresser l'avoir correspondant. | Anbei erhalten Sie den Beleg zu unserer Warenrücksendung. Bitte senden Sie uns die entsprechende Gutschrift. | In allegato il documento del nostro reso di merce. Vi preghiamo di inviarci la relativa nota di credito. | Juntamos o documento da nossa devolução de mercadoria. Agradecemos o envio da nota de crédito correspondente.
        Adjuntamos el documento de nuestra devolución de mercancía. Rogamos su reposición. | Please find attached the document for the goods we are returning. Please send us the replacement. | Veuillez trouver ci-joint le document de notre retour de marchandise. Merci de procéder à son remplacement. | Anbei erhalten Sie den Beleg zu unserer Warenrücksendung. Bitte liefern Sie Ersatz. | In allegato il documento del nostro reso di merce. Vi preghiamo di provvedere alla sostituzione. | Juntamos o documento da nossa devolução de mercadoria. Agradecemos a sua substituição.
        Pedido de compra {0} | Purchase order {0} | Bon de commande {0} | Bestellung {0} | Ordine di acquisto {0} | Nota de encomenda {0}
        Rogamos indiquen el número de este pedido en su albarán y en su factura. | Please quote this order number on your delivery note and invoice. | Merci d'indiquer le numéro de cette commande sur votre bon de livraison et votre facture. | Bitte geben Sie diese Bestellnummer auf Ihrem Lieferschein und Ihrer Rechnung an. | Si prega di indicare il numero di questo ordine sulla bolla di consegna e sulla fattura. | Agradecemos que indiquem o número desta encomenda na nota de entrega e na fatura.
        Adjuntamos nuestro pedido. Rogamos confirmen su recepción y la fecha de entrega. | Please find our purchase order attached. Kindly confirm receipt and the delivery date. | Veuillez trouver ci-joint notre bon de commande. Merci d'en confirmer la réception et la date de livraison. | Anbei erhalten Sie unsere Bestellung. Bitte bestätigen Sie den Eingang und den Liefertermin. | In allegato il nostro ordine di acquisto. Si prega di confermare la ricezione e la data di consegna. | Segue em anexo a nossa nota de encomenda. Agradecemos a confirmação da receção e da data de entrega.
        Entrega pendiente del pedido {0} | Outstanding delivery of purchase order {0} | Livraison en attente de la commande {0} | Ausstehende Lieferung der Bestellung {0} | Consegna in sospeso dell'ordine {0} | Entrega pendente da encomenda {0}
        Los siguientes artículos de nuestro pedido {0} están pendientes de entrega. Rogamos nos confirmen la fecha en la que los recibiremos. | The following items of our purchase order {0} are still to be delivered. Kindly confirm the date on which we will receive them. | Les articles suivants de notre commande {0} sont en attente de livraison. Merci de nous confirmer la date à laquelle nous les recevrons. | Die folgenden Artikel unserer Bestellung {0} stehen noch zur Lieferung aus. Bitte bestätigen Sie uns das Datum, an dem wir sie erhalten. | I seguenti articoli del nostro ordine {0} sono in attesa di consegna. Vi preghiamo di confermarci la data in cui li riceveremo. | Os seguintes artigos da nossa encomenda {0} estão pendentes de entrega. Agradecemos que nos confirmem a data em que os receberemos.
        fecha prevista: {0} | expected date: {0} | date prévue : {0} | voraussichtliches Datum: {0} | data prevista: {0} | data prevista: {0}
        Adjuntamos nuestro pedido modificado, que sustituye al enviado el {0}. Rogamos confirmen su recepción y la fecha de entrega. | Please find attached our revised purchase order, which replaces the one sent on {0}. Kindly confirm receipt and the delivery date. | Veuillez trouver ci-joint notre bon de commande modifié, qui remplace celui envoyé le {0}. Merci d'en confirmer la réception et la date de livraison. | Anbei erhalten Sie unsere geänderte Bestellung, die die Bestellung vom {0} ersetzt. Bitte bestätigen Sie den Eingang und den Liefertermin. | In allegato il nostro ordine di acquisto modificato, che sostituisce quello inviato il {0}. Si prega di confermare la ricezione e la data di consegna. | Segue em anexo a nossa nota de encomenda alterada, que substitui a enviada em {0}. Agradecemos a confirmação da receção e da data de entrega.
        Cantidad pedida: {0}. Cantidad cancelada: {1}. | Of {0} ordered, {1} will no longer be delivered. | Sur {0} commandés, {1} ne seront plus livrés. | Von {0} bestellten werden {1} nicht mehr geliefert. | Di {0} ordinati, {1} non saranno più consegnati. | De {0} encomendados, {1} já não serão entregues.
        Presupuesto sustituido por una versión posterior. | This quotation is no longer valid: there is a newer version. | Ce devis n'est plus valable : il existe une version plus récente. | Dieses Angebot ist nicht mehr gültig: Es gibt eine neuere Version. | Questo preventivo non è più valido: esiste una versione più recente. | Este orçamento já não é válido: existe uma versão mais recente.
        Este documento es un presupuesto (oferta) y no tiene carácter de factura. Los importes son válidos hasta la fecha indicada. | This document is a quotation (offer) and is not an invoice. The amounts are valid until the date shown. | Ce document est un devis (offre) et ne constitue pas une facture. Les montants sont valables jusqu'à la date indiquée. | Dieses Dokument ist ein Angebot und keine Rechnung. Die Beträge gelten bis zum angegebenen Datum. | Il presente documento è un preventivo (offerta) e non ha valore di fattura. Gli importi sono validi fino alla data indicata. | Este documento é um orçamento (proposta) e não tem valor de fatura. Os valores são válidos até à data indicada.
        No tiene carácter de factura. | This is not an invoice. | Ce document ne constitue pas une facture. | Dies ist keine Rechnung. | Non ha valore di fattura. | Não tem valor de fatura.
        Confirmación de pedido. No tiene carácter de factura. | Order confirmation. This is not an invoice. | Confirmation de commande. Ce document ne constitue pas une facture. | Auftragsbestätigung. Dies ist keine Rechnung. | Conferma d'ordine. Non ha valore di fattura. | Confirmação de encomenda. Não tem valor de fatura.
        Albarán de entrega de mercancía. No tiene carácter de factura. | Goods delivery note. This is not an invoice. | Bon de livraison de marchandises. Ce document ne constitue pas une facture. | Lieferschein. Dies ist keine Rechnung. | Bolla di consegna merci. Non ha valore di fattura. | Nota de entrega de mercadoria. Não tem valor de fatura.
        Justificante de devolución de mercancía. No tiene carácter de factura: si procede abonarla, se hace con una factura rectificativa. | Proof of goods returned. This is not an invoice: if a credit is due, it will be issued as a corrective invoice. | Justificatif de retour de marchandise. Ce document ne constitue pas une facture : si un avoir est dû, il fait l'objet d'une facture rectificative. | Nachweis der Warenrücksendung. Dies ist keine Rechnung: Eine etwaige Gutschrift erfolgt durch eine Rechnungskorrektur. | Giustificativo di reso merce. Non ha valore di fattura: l'eventuale accredito avviene con una fattura rettificativa. | Comprovativo de devolução de mercadoria. Não tem valor de fatura: se houver lugar a crédito, é feito com uma fatura retificativa.
        Conforme del cliente (nombre, fecha y firma) | Customer acceptance (name, date and signature) | Bon pour accord (nom, date et signature) | Auftrag erteilt (Name, Datum und Unterschrift) | Per accettazione (nome, data e firma) | Aceite pelo cliente (nome, data e assinatura)
        Recibí conforme (nombre, DNI y firma) | Received in good order (name, ID and signature) | Reçu conforme (nom, pièce d'identité et signature) | Ware ordnungsgemäß erhalten (Name, Ausweis und Unterschrift) | Ricevuto conforme (nome, documento e firma) | Recebido em conformidade (nome, documento e assinatura)
        Aviso de pago | Payment advice | Avis de paiement | Zahlungsavis | Avviso di pagamento | Aviso de pagamento
        Aviso de pago: {0} | Payment advice: {0} | Avis de paiement : {0} | Zahlungsavis: {0} | Avviso di pagamento: {0} | Aviso de pagamento: {0}
        Fecha de pago | Payment date | Date de paiement | Zahlungsdatum | Data di pagamento | Data de pagamento
        Medio de pago | Payment method | Mode de paiement | Zahlungsart | Metodo di pagamento | Meio de pagamento
        Transferencia | Bank transfer | Virement | Überweisung | Bonifico | Transferência
        Confirming | Confirming (supply chain finance) | Affacturage inversé | Reverse Factoring | Reverse factoring | Confirming
        Cuenta de abono | Credited account | Compte crédité | Gutschriftkonto | Conto di accredito | Conta de crédito
        Referencia del pago | Payment reference | Référence du paiement | Zahlungsreferenz | Riferimento del pagamento | Referência do pagamento
        Documentos | Documents | Documents | Belege | Documenti | Documentos
        Documento | Document | Document | Beleg | Documento | Documento
        Fecha | Date | Date | Datum | Data | Data
        Nuestro registro | Our reference | Notre référence | Unser Zeichen | Nostro riferimento | Nossa referência
        Importe | Amount | Montant | Betrag | Importo | Valor
        Hemos ordenado el pago de los documentos que se relacionan en el aviso adjunto. | We have arranged payment of the documents listed in the attached payment advice. | Nous avons ordonné le paiement des documents indiqués dans l'avis ci-joint. | Wir haben die Zahlung der im beigefügten Zahlungsavis aufgeführten Belege angewiesen. | Abbiamo disposto il pagamento dei documenti elencati nell'avviso allegato. | Ordenámos o pagamento dos documentos indicados no aviso em anexo.
        Página {0} de {1} | Page {0} of {1} | Page {0} sur {1} | Seite {0} von {1} | Pagina {0} di {1} | Página {0} de {1}
        Adjuntamos su factura. Gracias por su confianza. | Please find your invoice attached. Thank you for your business. | Veuillez trouver ci-joint votre facture. Merci de votre confiance. | Anbei erhalten Sie Ihre Rechnung. Vielen Dank für Ihr Vertrauen. | In allegato la vostra fattura. Grazie per la fiducia. | Segue em anexo a vossa fatura. Obrigado pela confiança.
        Adjuntamos nuestro presupuesto {0}, válido hasta el {1}. Quedamos a su disposición para cualquier duda. | Please find attached our quotation {0}, valid until {1}. Please contact us with any questions. | Veuillez trouver ci-joint notre devis {0}, valable jusqu'au {1}. Nous restons à votre disposition pour toute question. | Anbei erhalten Sie unser Angebot {0}, gültig bis {1}. Für Rückfragen stehen wir Ihnen gerne zur Verfügung. | In allegato il nostro preventivo {0}, valido fino al {1}. Restiamo a disposizione per qualsiasi chiarimento. | Segue em anexo o nosso orçamento {0}, válido até {1}. Ficamos ao dispor para qualquer esclarecimento.
        Adjuntamos su pedido. Quedamos a su disposición. | Please find your order attached. Please contact us with any questions. | Veuillez trouver ci-joint votre commande. Nous restons à votre disposition. | Anbei erhalten Sie Ihren Auftrag. Für Rückfragen stehen wir Ihnen gerne zur Verfügung. | In allegato il vostro ordine. Restiamo a disposizione. | Segue em anexo a vossa encomenda. Ficamos ao dispor.
        Adjuntamos el justificante de su devolución. | Please find attached the proof of your return. | Veuillez trouver ci-joint le justificatif de votre retour. | Anbei erhalten Sie den Nachweis Ihrer Warenrücksendung. | In allegato trova il giustificativo del suo reso. | Segue em anexo o comprovativo da sua devolução.
        Adjuntamos el albarán de entrega de su pedido. | Please find attached the delivery note for your order. | Veuillez trouver ci-joint le bon de livraison de votre commande. | Anbei erhalten Sie den Lieferschein zu Ihrer Bestellung. | In allegato la bolla di consegna del vostro ordine. | Segue em anexo a nota de entrega da vossa encomenda.
        """;

    /// <summary>Las menciones de los tipos de IVA que trae el programa. Si la empresa escribe otra, sale solo la suya.</summary>
    public const string Menciones = """
        Operación exenta de IVA (art. 20 Ley 37/1992). | VAT-exempt transaction (art. 20 of the Spanish VAT Act, 37/1992). | Opération exonérée de TVA (art. 20 de la loi espagnole 37/1992). | Steuerfreier Umsatz (Art. 20 des spanischen Gesetzes 37/1992). | Operazione esente da IVA (art. 20 della legge spagnola 37/1992). | Operação isenta de IVA (art. 20.º da lei espanhola 37/1992).
        Operación no sujeta a IVA (art. 7 Ley 37/1992). | Transaction outside the scope of VAT (art. 7 of the Spanish VAT Act, 37/1992). | Opération non soumise à la TVA (art. 7 de la loi espagnole 37/1992). | Nicht steuerbarer Umsatz (Art. 7 des spanischen Gesetzes 37/1992). | Operazione non soggetta a IVA (art. 7 della legge spagnola 37/1992). | Operação não sujeita a IVA (art. 7.º da lei espanhola 37/1992).
        Inversión del sujeto pasivo (art. 84.Uno.2º Ley 37/1992). | Reverse charge (art. 84.One.2 of the Spanish VAT Act, 37/1992). | Autoliquidation (art. 84.Uno.2º de la loi espagnole 37/1992). | Steuerschuldnerschaft des Leistungsempfängers (Art. 84.Uno.2º des spanischen Gesetzes 37/1992). | Inversione contabile (art. 84.Uno.2º della legge spagnola 37/1992). | IVA - autoliquidação (art. 84.Uno.2.º da lei espanhola 37/1992).
        Entrega intracomunitaria exenta (art. 25 Ley 37/1992). | Exempt intra-Community supply (art. 25 of the Spanish VAT Act, 37/1992). | Livraison intracommunautaire exonérée (art. 25 de la loi espagnole 37/1992). | Steuerfreie innergemeinschaftliche Lieferung (Art. 25 des spanischen Gesetzes 37/1992). | Cessione intracomunitaria non imponibile (art. 25 della legge spagnola 37/1992). | Transmissão intracomunitária isenta (art. 25.º da lei espanhola 37/1992).
        Operación exenta. Exportación de bienes (art. 21 Ley 37/1992). | Exempt transaction. Export of goods (art. 21 of the Spanish VAT Act, 37/1992). | Opération exonérée. Exportation de biens (art. 21 de la loi espagnole 37/1992). | Steuerfreie Ausfuhrlieferung (Art. 21 des spanischen Gesetzes 37/1992). | Operazione non imponibile. Esportazione di beni (art. 21 della legge spagnola 37/1992). | Operação isenta. Exportação de bens (art. 21.º da lei espanhola 37/1992).
        """;
}
