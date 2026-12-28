-- Anusphere NpNp Pilica
local s,id=GetID()
local counter=0x1e3c
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddSynchroMixProcedure(c,function(tc,sc)
		return Duel.GetLP(sc:GetControler())>=10000 and tc:IsNotTuner(sc) and tc:IsSetCard(SET_GUSTO)
	end,nil,nil,
		aux.Tuner(Card.IsSetCard,SET_ANUSPHERE),1,99)
	c:EnableCounterPermit(counter)
	local gate=Effect.CreateEffect(c)
	gate:SetType(EFFECT_TYPE_SINGLE)
	gate:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	gate:SetCode(EFFECT_SPSUMMON_CONDITION)
	gate:SetValue(function(e,se,sp)
		return not c:IsLocation(LOCATION_EXTRA) or Duel.GetLP(sp)>=10000
	end)
	c:RegisterEffect(gate)
	local immunity=Effect.CreateEffect(c)
	immunity:SetType(EFFECT_TYPE_SINGLE)
	immunity:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	immunity:SetCode(EFFECT_IMMUNE_EFFECT)
	immunity:SetRange(LOCATION_MZONE)
	immunity:SetCondition(function() return Duel.GetLP(c:GetControler())>=20000 end)
	immunity:SetValue(function(_,re) return re:GetOwnerPlayer()~=c:GetControler() end)
	c:RegisterEffect(immunity)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_MZONE)
	e:SetCategory(CATEGORY_TODECK+CATEGORY_DAMAGE+CATEGORY_COUNTER)
	e:SetTarget(s.target)
	e:SetOperation(s.operation)
	c:RegisterEffect(e)
end
function s.filter(tc)
	return (tc:IsSetCard(SET_GUSTO) or tc:IsSetCard(SET_ANUSPHERE)) and tc:IsAbleToDeck()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,800)
end
function s.defined(tc)
	return Era.Get("defined_actor",Era.OriginOwner(tc),Era.OriginCode(tc))>0
end
function s.stage(c,tp,trigger,count)
	Era.Trigger(c,trigger.."_opponent",nil,count,c)
	local targets=Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)
	for tc in aux.Next(targets) do
		local paired=count==2 or count==6 or count==8 or count==9
		Era.Trigger(c,trigger,tc,count,paired and c or tc)
		if count==3 and s.defined(tc) then Era.SetStatus(tc,ERA_FLAG_NAKED)
		elseif count==5 and s.defined(tc) then Era.GrantTouch(tc)
		elseif count==8 and Era.Get("pilica_stage8:"..Era.OriginOwner(c),Era.OriginOwner(tc),Era.OriginCode(tc))>0 then
			Era.SetAroused(tc,c)
		end
	end
end
function s.operation(e,tp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.filter),tp,LOCATION_GRAVE,0,1,1,nil):GetFirst()
	if not tc or Duel.SendtoDeck(tc,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0
		or not tc:IsLocation(LOCATION_DECK+LOCATION_EXTRA) then return end
	Duel.Damage(1-tp,800,REASON_EFFECT)
	if not c:IsRelateToEffect(e) or not c:IsFaceup() or not c:AddCounter(counter,1) then return end
	local count=c:GetCounter(counter)
	if count<=10 then s.stage(c,tp,"stage"..count,count) end
	if count>=10 then Duel.Win(tp,0x7a)
	elseif Duel.GetLP(1-tp)<=0 then s.stage(c,tp,"finish",0) end
end
