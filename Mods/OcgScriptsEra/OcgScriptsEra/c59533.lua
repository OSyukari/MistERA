--E.R.A.ShadDOLL.Wendigo
function c59533.initial_effect(c)
	--fusion material: 1 "Shaddoll" monster + 1 Fusion Monster
	c:EnableReviveLimit()
	aux.AddFusionProcFun2(c,aux.FilterBoolFunction(Card.IsFusionSetCard,SET_SHADDOLL),aux.FilterBoolFunction(Card.IsFusionType,TYPE_FUSION),true)
	c:SetSPSummonOnce(59533)
	--① Extra Deck Ignition (HOPT): send self from Extra Deck to GY; search up to min(3, floor(opp_permission_count/3)) distinct "E.R.A" cards
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(59533,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_EXTRA)
	e1:SetCountLimit(1,59533)
	e1:SetCondition(c59533.thcon)
	e1:SetCost(c59533.thcost)
	e1:SetTarget(c59533.thtg)
	e1:SetOperation(c59533.thop)
	c:RegisterEffect(e1)
	--② on Special Summon (HOPT): pay 1000 LP, target 1 opponent's card; banish it
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(59533,1))
	e2:SetCategory(CATEGORY_REMOVE)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_SPSUMMON_SUCCESS)
	e2:SetCountLimit(1,59533+100)
	e2:SetCost(c59533.rmcost)
	e2:SetTarget(c59533.rmtg)
	e2:SetOperation(c59533.rmop)
	c:RegisterEffect(e2)
end
function c59533.chainlm(e,rp,tp)
	return tp==rp
end
function c59533.searchlimit(tp)
	local perms=Era.Get("opp_permission_count",tp,0)
	local ct=math.floor(perms/3)
	if ct>3 then ct=3 end
	return ct
end
function c59533.thcon(e,tp,eg,ep,ev,re,r,rp)
	return Era.IsFemaleOpponentDuelist(tp) and c59533.searchlimit(tp)>=1
end
function c59533.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGraveAsCost() end
	Duel.SendtoGrave(c,REASON_COST)
end
function c59533.thfilter(c)
	return Era.IsEraCard(c) and c:IsAbleToHand()
end
function c59533.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c59533.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	if Era.IsFemaleOpponentDuelist(tp) then
		Duel.SetChainLimit(c59533.chainlm)
	end
end
function c59533.thop(e,tp,eg,ep,ev,re,r,rp)
	local maxct=c59533.searchlimit(tp)
	if maxct<1 then return end
	local g=Duel.GetMatchingGroup(c59533.thfilter,tp,LOCATION_DECK,0,nil)
	local avail=g:GetClassCount(Card.GetCode)
	if avail<1 then return end
	local ct=math.min(maxct,avail)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local sg=g:SelectSubGroup(tp,aux.dncheck,false,1,ct)
	if sg and #sg>0 then
		Duel.SendtoHand(sg,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,sg)
	end
end
function c59533.rmcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckLPCost(tp,1000) end
	Duel.PayLPCost(tp,1000)
end
function c59533.rmtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsOnField() and chkc:IsControler(1-tp) and chkc:IsAbleToRemove() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectTarget(tp,Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,1,0,0)
	if Era.IsFemaleOpponentDuelist(tp) then
		Duel.SetChainLimit(c59533.chainlm)
	end
end
function c59533.rmop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) then
		Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)
	end
end
