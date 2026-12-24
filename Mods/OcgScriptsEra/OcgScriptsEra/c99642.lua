--律魔のヴァルモニカ / Vaalmonica Melodemon
local s,id,o=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_RECOVER+CATEGORY_DESTROY+CATEGORY_DAMAGE+CATEGORY_REMOVE)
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
function s.stfilter(c)
	return c:IsFaceup() and c:IsType(TYPE_SPELL+TYPE_TRAP)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp,op)
	if op==nil then
		local both=Duel.IsExistingMatchingCard(s.bossfilter,tp,LOCATION_MZONE,0,1,nil)
		op=aux.SelectFromOptions(tp,{true,aux.Stringid(id,1)},{true,aux.Stringid(id,2)},{both,aux.Stringid(id,3)})
	end
	local ct=s.rescount(tp)
	local sel=Duel.GetFirstMatchingCard(s.selfilter,tp,LOCATION_MZONE,0,nil)
	if op==1 then
		Duel.Recover(tp,500,REASON_EFFECT)
		local dg=Duel.GetMatchingGroup(s.stfilter,tp,0,LOCATION_SZONE,nil)
		if #dg>0 then
			Duel.Destroy(dg,REASON_EFFECT)
		end
		if sel then
			Era.Trigger(s.srcCard(e,tp),"oral",sel,ct,nil,tp)
		end
	elseif op==2 then
		Duel.Damage(tp,500,REASON_EFFECT)
		local rg=Duel.GetMatchingGroup(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,nil)
		if #rg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
			local sg=rg:Select(tp,1,1,nil)
			Duel.HintSelection(sg)
			Duel.Remove(sg,POS_FACEUP,REASON_EFFECT)
		end
		if sel then
			Era.Trigger(s.srcCard(e,tp),"paizuri",sel,ct,nil,tp)
		end
	elseif op==3 then
		Duel.Recover(tp,500,REASON_EFFECT)
		Duel.Damage(tp,500,REASON_EFFECT)
		local dg=Duel.GetMatchingGroup(s.stfilter,tp,0,LOCATION_SZONE,nil)
		if #dg>0 then
			Duel.Destroy(dg,REASON_EFFECT)
		end
		local rg=Duel.GetMatchingGroup(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,nil)
		if #rg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
			local sg=rg:Select(tp,1,1,nil)
			Duel.HintSelection(sg)
			Duel.Remove(sg,POS_FACEUP,REASON_EFFECT)
		end
		if sel then
			Era.Trigger(s.srcCard(e,tp),"paizuri_oral",sel,ct,nil,tp)
		end
	end
end
