--79613 ハッキンレース (Edging Race)
local s,id=GetID()
function s.initial_effect(c)
	--① Activate: place 1 "Edging Race" from your hand/Deck/GY/banishment face-up in opponent's Field Zone
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.acttg)
	e1:SetOperation(s.actop)
	c:RegisterEffect(e1)
	--② Cannot be destroyed by card effects
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetRange(LOCATION_FZONE)
	e2:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e2:SetValue(1)
	c:RegisterEffect(e2)
	--③ Soft OPT (Main Phase): add 1 Arousal Counter to yourself, then choose: draw 1 / destroy self (at >=7 counters -> climax & send to GY + reset counters) / place 2 Arousal Counters on opponent
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_DRAW+CATEGORY_DESTROY)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCountLimit(1)
	e3:SetOperation(s.effop)
	c:RegisterEffect(e3)
	--④ Continuous: while opponent has more Arousal Counters than you, you take 0 battle damage
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_AVOID_BATTLE_DAMAGE)
	e4:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e4:SetRange(LOCATION_FZONE)
	e4:SetTargetRange(1,0)
	e4:SetCondition(s.bdcon)
	e4:SetValue(1)
	c:RegisterEffect(e4)
end

function s.get_arousal(p)
	return Duel.GetFlagEffect(p,id)>0 and Duel.GetFlagEffectLabel(p,id) or 0
end
function s.add_arousal(p,delta)
	local cur=s.get_arousal(p)+delta
	if cur<0 then cur=0 end
	if Duel.GetFlagEffect(p,id)==0 then
		Duel.RegisterFlagEffect(p,id,0,0,1,cur)
	else
		Duel.SetFlagEffectLabel(p,id,cur)
	end
	return cur
end

function s.plfilter(c)
	return c:IsCode(id) and not c:IsForbidden()
end
function s.acttg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.plfilter,tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE+LOCATION_REMOVED,0,1,e:GetHandler()) end
end
function s.actop(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.plfilter),tp,LOCATION_HAND+LOCATION_DECK+LOCATION_GRAVE+LOCATION_REMOVED,0,1,1,e:GetHandler()):GetFirst()
	if tc then
		local fc=Duel.GetFieldCard(1-tp,LOCATION_FZONE,0)
		if fc then Duel.SendtoGrave(fc,REASON_RULE) end
		Duel.MoveToField(tc,tp,1-tp,LOCATION_FZONE,POS_FACEUP,true)
	end
end

function s.effop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local my=s.add_arousal(tp,1)
	local op=Duel.SelectOption(tp,aux.Stringid(id,2),aux.Stringid(id,3),aux.Stringid(id,4))
	if op==0 then
		Duel.Draw(tp,1,REASON_EFFECT)
		Era.Trigger(c,"edge",nil,my,c)
	elseif op==1 then
		Duel.Destroy(c,REASON_EFFECT)
		if my>=7 and c:IsLocation(LOCATION_FZONE) then
			Duel.SendtoGrave(c,REASON_EFFECT)
			s.add_arousal(tp,-my)
			Era.Trigger(c,"climax",nil,my,c)
		else
			Era.Trigger(c,"edge",nil,my,c)
		end
	else
		local opp=s.add_arousal(1-tp,2)
		Era.Trigger(c,"edge",nil,opp,c)
	end
end

function s.bdcon(e)
	local tp=e:GetHandlerPlayer()
	return s.get_arousal(tp)<s.get_arousal(1-tp)
end
