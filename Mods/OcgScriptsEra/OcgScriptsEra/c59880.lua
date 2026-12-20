--59880 悪夢の調教師 (Nightmare Trainer)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,1,1)
	--Can only be Link Summoned while opponent's LP <= 0
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(s.splimit)
	c:RegisterEffect(e0)
	--① Main Phase (no OPT): if you control < 3 "Nightmare Training Room" (79608), optionally send 1 other S&T to GY, place 1 79608 from hand/Deck (or generate outside Deck)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCondition(s.plcon)
	e1:SetOperation(s.plop)
	c:RegisterEffect(e1)
	--② ATK becomes the original ATK of the Link Material used
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_MATERIAL_CHECK)
	e2:SetValue(s.valcheck)
	c:RegisterEffect(e2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_SPSUMMON_SUCCESS)
	e3:SetCondition(s.atkcon)
	e3:SetOperation(s.atkop)
	e3:SetLabelObject(e2)
	c:RegisterEffect(e3)
end

function s.splimit(e,se,sp,st)
	if (st&SUMMON_TYPE_LINK)==SUMMON_TYPE_LINK then
		return Duel.GetLP(1-sp)<=0
	end
	return true
end

function s.roomfilter(c)
	return c:IsFaceup() and c:IsCode(79608)
end
function s.plcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetMatchingGroupCount(s.roomfilter,tp,LOCATION_SZONE,0,nil)<3
end
function s.otherst(c)
	return not c:IsCode(79608) and c:IsAbleToGrave()
end
function s.plfilter(c)
	return c:IsCode(79608) and not c:IsForbidden()
end
function s.plop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local og=Duel.GetMatchingGroup(s.otherst,tp,LOCATION_SZONE,0,nil)
	if #og>0 and (Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 or Duel.SelectYesNo(tp,aux.Stringid(id,1))) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local sg=og:Select(tp,1,1,nil)
		Duel.SendtoGrave(sg,REASON_EFFECT)
	end
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	local rg=Duel.GetMatchingGroup(s.plfilter,tp,LOCATION_HAND+LOCATION_DECK,0,nil)
	local tc=nil
	if #rg>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
		tc=rg:Select(tp,1,1,nil):GetFirst()
	else
		tc=Duel.CreateToken(tp,79608)
	end
	if tc and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		Era.Trigger(c,"place_room",tc,0,c)
	end
end

function s.valcheck(e,c)
	local g=c:GetMaterial()
	local tc=g and g:GetFirst()
	e:SetLabel(tc and math.max(0,tc:GetBaseAttack()) or 0)
end
function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_LINK)
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local atk=e:GetLabelObject():GetLabel()
	if atk>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_SET_ATTACK)
		e1:SetValue(atk)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD_DISABLE)
		c:RegisterEffect(e1)
	end
end
