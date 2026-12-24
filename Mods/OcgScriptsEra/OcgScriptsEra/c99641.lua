--愛律のヴァルモニカ / Vaalmonica Amorhythm
local s,id,o=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_RECOVER+CATEGORY_DAMAGE+CATEGORY_POSITION)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.condition)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.cfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_VAALMONICA) and c:IsOriginalType(TYPE_MONSTER)
end
function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.cfilter,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.bossfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_VAALMONICA) and c:IsType(TYPE_SYNCHRO+TYPE_LINK)
end
function s.selfilter(c)
	return c:IsFaceup() and c:IsCode(23093373,1340142,59643)
end
function s.rescount(tp)
	local g=Duel.GetMatchingGroup(aux.AND(Card.IsFaceup,Card.IsSetCard),tp,LOCATION_ONFIELD,0,nil,SET_VAALMONICA)
	local ct=0
	for tc in aux.Next(g) do
		ct=ct+tc:GetCounter(0x6a)
	end
	return ct
end
function s.srcCard(e,tp)
	local c=e:GetHandler()
	if c and c:GetOriginalCode()==id then return c end
	return Duel.GetFirstMatchingCard(Card.IsOriginalCodeRule,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,nil,id) or c
end
function s.apply1(e,tp)
	local ct=s.rescount(tp)
	Duel.Recover(tp,500,REASON_EFFECT)
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e1:SetTargetRange(LOCATION_ONFIELD,0)
	e1:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_VAALMONICA))
	e1:SetValue(1)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
	local sel=Duel.GetFirstMatchingCard(s.selfilter,tp,LOCATION_MZONE,0,nil)
	if sel then
		Era.Trigger(s.srcCard(e,tp),"kiss",sel,ct,nil,tp)
	end
end
function s.apply2(e,tp)
	local ct=s.rescount(tp)
	Duel.Damage(tp,500,REASON_EFFECT)
	local g=Duel.GetMatchingGroup(Card.IsCanTurnSet,tp,0,LOCATION_MZONE,nil)
	if #g>0 then
		Duel.ChangePosition(g,POS_FACEDOWN_DEFENSE)
	end
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e1:SetCode(EVENT_PHASE+PHASE_END)
	e1:SetCountLimit(1)
	e1:SetOperation(s.flipop)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
	local sel=Duel.GetFirstMatchingCard(s.selfilter,tp,LOCATION_MZONE,0,nil)
	if sel then
		Era.Trigger(s.srcCard(e,tp),"expose",sel,ct,nil,tp)
	end
end
function s.flipop(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(Card.IsFacedown,tp,0,LOCATION_MZONE,nil)
	if #g>0 then
		Duel.ChangePosition(g,POS_FACEUP_DEFENSE)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp,op)
	if op==nil then
		local both=Duel.IsExistingMatchingCard(s.bossfilter,tp,LOCATION_MZONE,0,1,nil)
		op=aux.SelectFromOptions(tp,{true,aux.Stringid(id,1)},{true,aux.Stringid(id,2)},{both,aux.Stringid(id,3)})
	end
	if op==1 then
		s.apply1(e,tp)
	elseif op==2 then
		s.apply2(e,tp)
	elseif op==3 then
		s.apply1(e,tp)
		s.apply2(e,tp)
	end
end
