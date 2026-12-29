--ィークギア・スレイブチェインパッチワーク (MadMachine Slave Chain Patchwork)
function c79894.initial_effect(c)
	--① Quick-Play (HOPT): send 1 card from hand + 1 MadMachine you control + 1 opp monster to GY -> SS 1 MadMachine Fusion from EX Deck (no direct attacks this turn)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,79894+EFFECT_COUNT_CODE_OATH)
	e1:SetCost(c79894.cost)
	e1:SetTarget(c79894.target)
	e1:SetOperation(c79894.activate)
	c:RegisterEffect(e1)
end
function c79894.mmfilter(c,tp)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE) and c:IsAbleToGraveAsCost()
		and Duel.IsExistingMatchingCard(c79894.fusfilter,tp,LOCATION_EXTRA,0,1,nil,tp,c)
end
function c79894.fusfilter(c,tp,mc)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_FUSION)
		and Duel.GetLocationCountFromEx(tp,tp,mc,c)>0
end
function c79894.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToGraveAsCost,tp,LOCATION_HAND,0,1,c)
		and Duel.IsExistingMatchingCard(c79894.mmfilter,tp,LOCATION_MZONE,0,1,nil,tp)
		and Duel.IsExistingMatchingCard(Card.IsAbleToGraveAsCost,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g1=Duel.SelectMatchingCard(tp,Card.IsAbleToGraveAsCost,tp,LOCATION_HAND,0,1,1,c)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g2=Duel.SelectMatchingCard(tp,c79894.mmfilter,tp,LOCATION_MZONE,0,1,1,nil,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g3=Duel.SelectMatchingCard(tp,Card.IsAbleToGraveAsCost,tp,0,LOCATION_MZONE,1,1,nil)
	g1:Merge(g2)
	g1:Merge(g3)
	-- Preserve any stored host from the tributed MadMachine (or opponent monster) before sending to GY.
	local mc=g2:GetFirst()
	local oc=g3:GetFirst()
	local stored=(mc and Era.MachineHost(mc)) or (oc and Era.MachineHost(oc)) or nil
	e:SetLabelObject(stored)
	Duel.SendtoGrave(g1,REASON_COST)
end
function c79894.spfilter(c,e,tp)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_FUSION)
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false)
		and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
end
function c79894.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(function(sc) return sc:IsSetCard(SET_MAD_MACHINE) and sc:IsType(TYPE_FUSION) and sc:IsCanBeSpecialSummoned(e,0,tp,true,false) end,tp,LOCATION_EXTRA,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function c79894.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_FIELD)
	e0:SetCode(EFFECT_CANNOT_DIRECT_ATTACK)
	e0:SetTargetRange(LOCATION_MZONE,0)
	e0:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e0,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c79894.spfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,true,false,POS_FACEUP)>0 then
		tc:CompleteProcedure()
		local stored=e:GetLabelObject()
		if stored then Era.MachineIntake(tc,stored) end
		local host=Era.MachineHost(tc)
		if host then Era.Trigger(c,"call",host,0,tc) end
	end
end
