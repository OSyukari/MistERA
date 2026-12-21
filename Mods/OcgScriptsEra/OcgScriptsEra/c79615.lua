--79615 クロス・ソウル！？ (Soul Exchange!?)
local s,id=GetID()
function s.initial_effect(c)
	--① Quick-Play: Target 1 female monster and 1 male monster on the field -> swap their souls/names and negate their effects until end of turn
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DISABLE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return false end
	if chk==0 then return Duel.IsExistingTarget(Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil)
		and Duel.IsExistingTarget(Era.MaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local g1=Duel.SelectTarget(tp,Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local g2=Duel.SelectTarget(tp,Era.MaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,g1:GetFirst())
	g1:Merge(g2)
	Duel.SetOperationInfo(0,CATEGORY_DISABLE,g1,2,0,0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(function(tc) return tc:IsRelateToEffect(e) and tc:IsFaceup() end,nil)
	if #g~=2 then return end
	local tc1=g:GetFirst()
	local tc2=g:GetNext()
	local code1,owner1=Era.OriginCode(tc1),Era.OriginOwner(tc1)
	local code2,owner2=Era.OriginCode(tc2),Era.OriginOwner(tc2)
	Era.SetOrigin(tc1,code2,owner2,RESET_EVENT+RESETS_STANDARD)
	Era.SetOrigin(tc2,code1,owner1,RESET_EVENT+RESETS_STANDARD)
	for tc in aux.Next(g) do
		Era.SetStatus(tc,ERA_FLAG_SOUL_SWAPPED)
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(e1)
		local e2=e1:Clone()
		e2:SetCode(EFFECT_DISABLE_EFFECT)
		tc:RegisterEffect(e2)
	end
	Era.Trigger(c,"swap",g,0,c)
end
