--The Warden & The Pet (飼主と飼竜)
function c59775.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcCodeFun(c,68468459,aux.FilterBoolFunction(Card.IsFusionSetCard,SET_ECCLESIA),1,true,true)
	--① During opponent's turn, gains 5000 ATK
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCondition(c59775.atkcon)
	e1:SetValue(5000)
	c:RegisterEffect(e1)
	--② Quick Effect (HOPT): while you control another "Dogmarra" monster, when opp activates a monster effect: Tribute 1 "Dogmarra" monster; negate & destroy
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_CHAINING)
	e2:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,59775+100)
	e2:SetCondition(c59775.negcon)
	e2:SetCost(c59775.negcost)
	e2:SetTarget(c59775.negtg)
	e2:SetOperation(c59775.negop)
	c:RegisterEffect(e2)
	--③ Sent from field to GY (HOPT): SS 1 Level 4 "Ecclesia" monster from your GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_TO_GRAVE)
	e3:SetCountLimit(1,59775+200)
	e3:SetCondition(c59775.spcon)
	e3:SetTarget(c59775.sptg)
	e3:SetOperation(c59775.spop)
	c:RegisterEffect(e3)
	--End Phase narration event (EraDuel_59775_endPhase)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(c59775.epop)
	c:RegisterEffect(e4)
end
function c59775.atkcon(e)
	return Duel.GetTurnPlayer()==1-e:GetHandlerPlayer()
end
function c59775.dogfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_DOGMARRA)
end
function c59775.negcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and re:IsActiveType(TYPE_MONSTER) and Duel.IsChainNegatable(ev)
		and Duel.IsExistingMatchingCard(c59775.dogfilter,tp,LOCATION_MZONE,0,1,e:GetHandler())
end
function c59775.costfilter(c)
	return c:IsSetCard(SET_DOGMARRA) and c:IsType(TYPE_MONSTER) and c:IsReleasable()
end
function c59775.negcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c59775.costfilter,tp,LOCATION_MZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g=Duel.SelectMatchingCard(tp,c59775.costfilter,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.Release(g,REASON_COST)
end
function c59775.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsDestructable() and re:GetHandler():IsRelateToEffect(re) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
end
function c59775.negop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.NegateActivation(ev) and re:GetHandler():IsRelateToEffect(re) then
		Duel.Destroy(eg,REASON_EFFECT)
	end
end
function c59775.spcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsPreviousLocation(LOCATION_ONFIELD)
end
function c59775.spfilter(c,e,tp)
	return c:IsSetCard(SET_ECCLESIA) and c:IsLevel(4) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c59775.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c59775.spfilter,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE)
end
function c59775.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c59775.spfilter),tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end
function c59775.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local m=Duel.GetMatchingGroup(function(tc) return tc:IsCode(68468459) end,tp,LOCATION_MZONE+LOCATION_GRAVE+LOCATION_REMOVED,0,c):GetFirst()
	if not m then
		m=Duel.GetMatchingGroup(function(tc) return Era.IsMale(tc) end,tp,LOCATION_MZONE+LOCATION_GRAVE,0,c):GetFirst()
	end
	if m then Era.Trigger(c,"endPhase_pet",m,0,c) end
	Era.Trigger(c,"endPhase_master",c,0,c)
end
