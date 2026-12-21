-- Anusphere - Bitch Tail
local s,id=c39553,39553
function s.initial_effect(c)
	local T=Era.Anusphere
	T.union(c,id,s.release,s.replace)
	T.equipEffect(c,EFFECT_INDESTRUCTABLE_EFFECT,1)
	T.equipEffect(c,EFFECT_ERA_AROUSED,1)
end
function s.take(c,p,tc)
	if not tc:IsFaceup() or not tc:IsLocation(LOCATION_MZONE) or tc:IsControler(p)
		or Duel.GetLocationCount(p,LOCATION_MZONE)<=0 or Duel.GetControl(tc,p)==0 then return false end
	local mark=Effect.CreateEffect(c)
	mark:SetType(EFFECT_TYPE_SINGLE)
	mark:SetCode(EFFECT_ADD_SETCODE)
	mark:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	mark:SetValue(SET_BITCH)
	mark:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(mark)
	return true
end
function s.replace(c,p,tc)
	if tc:IsFaceup() and tc:IsLocation(LOCATION_MZONE) and tc:IsControler(p)
		and Duel.GetLocationCount(1-p,LOCATION_MZONE)>0 and Duel.GetControl(tc,1-p)>0 then
		Duel.Draw(p,1,REASON_EFFECT)
	end
end
function s.release(c,tp,tc)
	if not s.take(c,tp,tc) or tc:GetLevel()<=0 or tc:GetLevel()==4
		or not Duel.SelectYesNo(tp,aux.Stringid(id,0)) then return end
	local lv=Effect.CreateEffect(c)
	lv:SetType(EFFECT_TYPE_SINGLE)
	lv:SetCode(EFFECT_CHANGE_LEVEL)
	lv:SetValue(4)
	lv:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(lv)
	Era.Trigger(c,"tail_level",tc,300,tc)
end
