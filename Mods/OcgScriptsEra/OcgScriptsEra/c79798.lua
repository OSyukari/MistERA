--79798 堕影霊衣の夜伽儀 (Night Service Rite of the Fallen Nekroz)
local s,id=GetID()
local SET_FALLEN_NEKROZ=SET_FALLEN_NEKROZ or 0xe80

function s.initial_effect(c)
	--Can activate from hand by sending 1 other "Fallen Nekroz" card from hand/field to GY
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	e0:SetCondition(s.handcon)
	c:RegisterEffect(e0)
	--① Tribute 1 Female "Fallen Nekroz" from Deck (+ optional matching EX Female), Ritual Summon up to that many "Fallen Nekroz" Rituals
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.actcost)
	e1:SetTarget(s.acttg)
	e1:SetOperation(s.actop)
	c:RegisterEffect(e1)
	--② GY Quick Effect during Battle Phase: Banish self; equipped Female monster gains 500 ATK per Ritual Monster Card in your S/T Zone
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_ATKCHANGE)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetHintTiming(TIMING_BATTLE_START+TIMING_ATTACK+TIMING_BATTLE_STEP_END+TIMING_BATTLE_PHASE,TIMING_BATTLE_START+TIMING_ATTACK+TIMING_BATTLE_STEP_END+TIMING_BATTLE_PHASE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.atkcon)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.atktg)
	e2:SetOperation(s.atkop)
	c:RegisterEffect(e2)
end

function s.handcostfilter(c)
	return c:IsSetCard(SET_FALLEN_NEKROZ) and c:IsAbleToGraveAsCost()
		and (not c:IsLocation(LOCATION_ONFIELD) or c:IsFaceup())
end
function s.handcon(e)
	local c=e:GetHandler()
	return Duel.IsExistingMatchingCard(s.handcostfilter,c:GetControler(),LOCATION_HAND+LOCATION_ONFIELD,0,1,c)
end
function s.actcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		if c:IsStatus(STATUS_ACT_FROM_HAND) then
			return Duel.IsExistingMatchingCard(s.handcostfilter,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,c)
		end
		return true
	end
	if c:IsStatus(STATUS_ACT_FROM_HAND) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local g=Duel.SelectMatchingCard(tp,s.handcostfilter,tp,LOCATION_HAND+LOCATION_ONFIELD,0,1,1,c)
		Duel.SendtoGrave(g,REASON_COST)
	end
end

function s.deckmatfilter(c)
	return c:IsSetCard(SET_FALLEN_NEKROZ) and c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToGrave()
end
function s.ritfilter(c,e,tp)
	return c:IsSetCard(SET_FALLEN_NEKROZ) and c:IsType(TYPE_RITUAL) and c:IsType(TYPE_MONSTER)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_RITUAL,tp,true,true)
end
function s.acttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingMatchingCard(s.deckmatfilter,tp,LOCATION_DECK,0,1,nil)
			and Duel.IsExistingMatchingCard(s.ritfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE)
end
function s.opp_ex_types(tp)
	local mask=0
	local g=Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		for _,t in ipairs({TYPE_FUSION,TYPE_SYNCHRO,TYPE_XYZ,TYPE_LINK}) do
			if tc:IsType(t) then mask=bit.bor(mask,t) end
		end
	end
	return mask
end
function s.exmatfilter(c,mask)
	return Era.IsFemale(c) and bit.band(c:GetType(),mask)~=0 and c:IsAbleToGrave()
end
function s.actop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local dg=Duel.SelectMatchingCard(tp,s.deckmatfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #dg==0 or Duel.SendtoGrave(dg,REASON_EFFECT+REASON_RELEASE)==0 then return end
	local count=1
	local mask=s.opp_ex_types(tp)
	if mask~=0 and Duel.IsExistingMatchingCard(s.exmatfilter,tp,LOCATION_EXTRA,0,1,nil,mask)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local exg=Duel.SelectMatchingCard(tp,s.exmatfilter,tp,LOCATION_EXTRA,0,1,1,nil,mask)
		if #exg>0 and Duel.SendtoGrave(exg,REASON_EFFECT+REASON_RELEASE)>0 then
			count=count+1
		end
	end
	for i=1,count do
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then break end
		local rg=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.ritfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE,0,nil,e,tp)
		if #rg==0 then break end
		if i>1 and not Duel.SelectYesNo(tp,aux.Stringid(id,3)) then break end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local sc=rg:Select(tp,1,1,nil):GetFirst()
		if sc and Duel.SpecialSummon(sc,SUMMON_TYPE_RITUAL,tp,tp,true,true,POS_FACEUP)>0 then
			sc:CompleteProcedure()
		else
			break
		end
	end
end

function s.szritfilter(c)
	return c:IsFaceup() and c:IsOriginalType(TYPE_RITUAL) and c:IsOriginalType(TYPE_MONSTER)
end
function s.atkfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and c:GetEquipCount()>0
end
function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
end
function s.atktg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.IsExistingMatchingCard(s.szritfilter,tp,LOCATION_SZONE,0,1,nil)
			and Duel.IsExistingMatchingCard(s.atkfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil)
	end
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local ct=Duel.GetMatchingGroupCount(s.szritfilter,tp,LOCATION_SZONE,0,nil)
	if ct<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local g=Duel.SelectMatchingCard(tp,s.atkfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	local tc=g:GetFirst()
	if not tc then return end
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(ct*500)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	tc:RegisterEffect(e1)
	Era.Trigger(e:GetHandler(),"night",tc)
end
