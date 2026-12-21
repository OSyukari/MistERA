-- Ɽꓤ Unit DestroyeⱤꓤ
local s,id=GetID()
local R=Era.Rogue
function s.initial_effect(c)
	local e=R.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,0)
	e:SetCategory(CATEGORY_REMOVE)
	e:SetCountLimit(1)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return R.count(tp,R.ready)>0 end
		local max=Duel.GetMatchingGroupCount(function(tc)
			return tc:IsAbleToRemove() and tc:IsCanBeEffectTarget(e)
		end,tp,0,LOCATION_ONFIELD,nil)
		e:SetLabel(R.lock(c,tp,1,math.min(max,R.count(tp,R.ready))))
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_ONFIELD) and chkc:IsAbleToRemove() end
		if chk==0 then return Duel.IsExistingTarget(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,1,nil) end
		local n=e:GetLabel()
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local g=Duel.SelectTarget(tp,Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,n,n,nil)
		Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,n,0,0)
	end)
	e:SetOperation(function(e,tp)
		Era.Trigger(c,"destroy",c)
		local g=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(Card.IsRelateToEffect,nil,e)
		if #g>0 then Duel.Remove(g,POS_FACEUP,REASON_EFFECT) end
	end)
	c:RegisterEffect(e)
	local p=R.effect(c,EFFECT_TYPE_SINGLE,EFFECT_INDESTRUCTABLE,LOCATION_MZONE)
	p:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	p:SetCondition(function() return R.count(c:GetControler(),R.locked)>0 end)
	p:SetValue(1)
	c:RegisterEffect(p)
	local a=p:Clone()
	a:SetCode(EFFECT_UPDATE_ATTACK)
	a:SetValue(function() return R.count(c:GetControler(),R.locked)*500 end)
	c:RegisterEffect(a)
end
