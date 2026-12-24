--淫導のヴァルモニカ / Vaalmonica Induzione
local s,id,o=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_RECOVER+CATEGORY_DAMAGE+CATEGORY_SPECIAL_SUMMON)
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
function s.synfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_VAALMONICA) and c:IsType(TYPE_SYNCHRO)
end
function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_VAALMONICA) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.selfilter(c)
	return c:IsFaceup() and c:IsCode(23093373,59643)
end
function s.srcCard(e,tp)
	local c=e:GetHandler()
	if c and c:GetOriginalCode()==id then return c end
	return Duel.GetFirstMatchingCard(Card.IsOriginalCodeRule,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,nil,id) or c
end
function s.apply1(e,tp)
	Duel.Recover(tp,500,REASON_EFFECT)
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e1:SetTargetRange(LOCATION_ONFIELD,0)
	e1:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_VAALMONICA))
	e1:SetValue(aux.indoval)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
	local sel=Duel.GetFirstMatchingCard(s.selfilter,tp,LOCATION_MZONE,0,nil)
	if sel then
		Era.Trigger(s.srcCard(e,tp),"anal",sel,0,nil,tp)
	end
end
function s.apply2(e,tp)
	Duel.Damage(tp,500,REASON_EFFECT)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.spfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,nil,e,tp)
		if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,4)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local sg=g:Select(tp,1,1,nil)
			Duel.SpecialSummon(sg,0,tp,tp,false,false,POS_FACEUP)
		end
	end
	local sel=Duel.GetFirstMatchingCard(s.selfilter,tp,LOCATION_MZONE,0,nil)
	if sel then
		Era.Trigger(s.srcCard(e,tp),"vaginal",sel,0,nil,tp)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp,op)
	if op==nil then
		local both=Duel.IsExistingMatchingCard(s.synfilter,tp,LOCATION_MZONE,0,1,nil)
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
