--カタルシスター・エリステラ (59781)
local s,id=c59781,59781
function s.initial_effect(c)
	aux.AddSynchroProcedure(c,s.tfilter,aux.NonTuner(s.ntfilter),1)
	c:EnableReviveLimit()
	--① On Synchro Summon or your Main Phase: place 1 Evil Spirit Monster S/T from your GY or 1 monster from opp GY into your S/T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.plcon)
	e1:SetTarget(s.pltg)
	e1:SetOperation(s.plop)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id)
	e2:SetTarget(s.pltg)
	e2:SetOperation(s.plop)
	c:RegisterEffect(e2)
	--② When opponent activates a card/effect: send 1 Evil Spirit or Monster Card from your S/T Zone to GY; spin up to 1 opp field + up to 1 opp GY card
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_TODECK)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_CHAINING)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+100000)
	e3:SetCondition(s.tdcon)
	e3:SetCost(s.tdcost)
	e3:SetTarget(s.tdtg)
	e3:SetOperation(s.tdop)
	c:RegisterEffect(e3)
	--End Phase erosion (JP 59781 L313-321) and attack flavor cue (JP 59781 L322-325)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(s.epop)
	c:RegisterEffect(e4)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e5:SetCode(EVENT_ATTACK_ANNOUNCE)
	e5:SetOperation(s.atkop)
	c:RegisterEffect(e5)
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsFaceup() then Era.Trigger(c,"endPhase",c,0,c) end
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsFaceup() then Era.Trigger(c,"attack",c,0,c) end
end
function s.tfilter(c)
	return c:IsCode(79780,59780)
end
function s.ntfilter(c)
	return c:IsRace(RACE_SPELLCASTER) and c:IsAttribute(ATTRIBUTE_LIGHT)
end
function s.plcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_SYNCHRO)
end
function s.plfilter(c,tp)
	if c:IsForbidden() then return false end
	if c:IsControler(tp) then
		return Era.IsEvilSpiritMonsterST(c)
	else
		return c:IsType(TYPE_MONSTER)
	end
end
function s.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.plfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil,tp) end
end
function s.plop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.plfilter),tp,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil,tp)
	local tc=g:GetFirst()
	if not tc then return end
	local loc=LOCATION_SZONE
	local isTrap=tc:IsType(TYPE_TRAP)
	if Duel.MoveToField(tc,tp,tp,loc,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(isTrap and (TYPE_TRAP+TYPE_CONTINUOUS) or (TYPE_SPELL+TYPE_CONTINUOUS))
		tc:RegisterEffect(e1)
		local c=e:GetHandler()
		if tc:GetOriginalType()&TYPE_MONSTER~=0 then
			Era.Trigger(c,"capture_target",tc,0,c)
		else
			Era.Trigger(c,"capture",c,0,c)
		end
	end
end
function s.tdcon(e,tp,eg,ep,ev,re,r,rp)
	return ep==1-tp
end
function s.costfilter(c)
	return c:IsFaceup() and (c:IsSetCard(SET_EVIL_SPIRIT) or (c:GetOriginalType()&TYPE_MONSTER~=0)) and c:IsAbleToGraveAsCost()
end
function s.tdcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.costfilter,tp,LOCATION_SZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.costfilter,tp,LOCATION_SZONE,0,1,1,nil)
	e:SetLabelObject(g:GetFirst())
	Duel.SendtoGrave(g,REASON_COST)
end
function s.tdtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD+LOCATION_GRAVE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,1-tp,LOCATION_ONFIELD+LOCATION_GRAVE)
end
function s.tdop(e,tp,eg,ep,ev,re,r,rp)
	local sg=Group.CreateGroup()
	local g1=Duel.GetMatchingGroup(Card.IsAbleToDeck,tp,0,LOCATION_ONFIELD,nil)
	if #g1>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local s1=g1:Select(tp,0,1,nil)
		sg:Merge(s1)
	end
	local g2=Duel.GetMatchingGroup(aux.NecroValleyFilter(Card.IsAbleToDeck),tp,0,LOCATION_GRAVE,nil)
	if #g2>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local s2=g2:Select(tp,0,1,nil)
		sg:Merge(s2)
	end
	if #sg>0 then
		Duel.HintSelection(sg)
		Duel.SendtoDeck(sg,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)
		local c=e:GetHandler()
		local costCard=e:GetLabelObject()
		if not costCard then return end
		if not costCard:IsSetCard(SET_EVIL_SPIRIT) and costCard:GetOriginalType()&TYPE_MONSTER~=0 then
			Era.Trigger(c,"service_target",costCard,0,c)
		else
			Era.Trigger(c,"service",c,0,c)
		end
	end
end
